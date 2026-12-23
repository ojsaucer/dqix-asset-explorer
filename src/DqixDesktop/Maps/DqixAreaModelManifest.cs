using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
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
        public string Name, StoredName;   // Name is the BMBL declaration; StoredName is the stored .nsbtx stem
        public MemberIdentity Member;   // null when the AMBL does not store <name>.nsbtx
        public bool Aliased { get { return !String.IsNullOrEmpty(StoredName) && !String.Equals(StoredName, Name, StringComparison.Ordinal); } }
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
            List<DqixAreaScenes.Instruction> instructions;
            try { instructions = DqixAreaScenes.ReadScript(member.Data); }
            catch (InvalidDataException) { continue; }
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
            string storedName, aliasError;
            DqixAreaScenes.Member stored = DqixAreaScenes.ResolveBankMember(ambl, name, out storedName, out aliasError);
            if (aliasError != null) { result.Blockers.Add(aliasError); continue; }
            if (stored == null) { result.Blockers.Add("Missing BMBL shared texture bank: " + name); continue; }
            result.Banks.Add(new BankRecord { Name = name, StoredName = storedName, Member = Identity(stored) });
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

// C# preparation step: builds AREA_MODEL_MANIFEST directly from the workspace map data.
// No script, no external tool. The build stamp records the input file shape and output
// hashes, so Ensure reuses an existing matching manifest without rewriting it.
public static class DqixAreaModelManifestBuilder
{
    public const string DecompCommit = "0b28ea8118a11dec15116562829e2c09aa3bcc5f";
    public const string ManifestFile = "dqix-area-model-manifest.json";
    public const string SummaryFile = "dqix-area-model-manifest-summary.json";
    public const string SourceStampFile = "dqix-area-model-manifest-source.json";
    public const string RelativeMapRoot = "UNPACKED/data/data/map";

    public sealed class EnsureResult
    {
        public bool Built, Reused, Skipped;
        public int Areas, Supported, Blocked;
        public string OutputDirectory, Message;
        public double Milliseconds;
    }

    sealed class MapFileInfo
    {
        public string Path, Name;
        public long Length, Ticks;
    }
    sealed class SourceSnapshot
    {
        public string MapRoot, MapRootRelative, Stamp, LegacyStamp;
        public List<MapFileInfo> Amdj = new List<MapFileInfo>();
        public List<MapFileInfo> Ambl = new List<MapFileInfo>();
        public List<MapFileInfo> All = new List<MapFileInfo>();
        public long TotalBytes;
    }
    sealed class MapFileEntry
    {
        public string Area, MemberName, Status;
        public bool Unavailable;
        public readonly List<string> Groups = new List<string>();
        public readonly List<string> Scripts = new List<string>();
    }
    sealed class ModelIndexEntry
    {
        public string DecodedSHA256;
        public readonly List<string> Names = new List<string>();
        public readonly List<MapFileEntry> MapFiles = new List<MapFileEntry>();
        public readonly Dictionary<string, MapFileEntry> ByKey = new Dictionary<string, MapFileEntry>(StringComparer.Ordinal);
    }
    sealed class SharedAmblPair
    {
        public string Area, AmblPath, AmblSHA256;
    }
    sealed class Receipt
    {
        public string Path, SHA256;
    }
    sealed class AreaEntry
    {
        public string Area, AmblPath, AmdjPath, AmblSHA256, AmdjSHA256, ReadFailure;
        public DqixAreaModelManifest.Result Result;
        public DqixAreaScenes.Archive Amdj;
        public bool Supported;
    }
    sealed class TotalsData
    {
        public int AreasSurveyed, SupportedAreas, BlockedAreas, Declarations, DeclaredModels, DeclaredPackages, DeclaredCollisions;
        public int MissingModelMembers, UnavailableRecords, Placements6F, PlacementPairs73, PlacementTotal;
        public int StoredModels, DeclaredStoredModels, UnattachedModels, UniqueModelHashes, SharedModelHashes;
    }

    public static EnsureResult Ensure(string workspace, Action<string> log, CancellationToken token)
    {
        string configured = Environment.GetEnvironmentVariable("DQIX_AREA_MODEL_MANIFEST");
        return Ensure(workspace, String.IsNullOrEmpty(configured) ? null : configured, log, token);
    }

    public static EnsureResult Ensure(string workspace, string outputDirectory, Action<string> log, CancellationToken token)
    {
        if (log == null) log = delegate(string message) { };
        Stopwatch clock = Stopwatch.StartNew();
        EnsureResult result = new EnsureResult();
        if (String.IsNullOrEmpty(workspace)) throw new ArgumentException("workspace");
        token.ThrowIfCancellationRequested();
        string ws = Path.GetFullPath(workspace);
        string mapRoot = Path.GetFullPath(Path.Combine(ws, "UNPACKED", "data", "data", "map"));
        if (!Directory.Exists(mapRoot))
        {
            result.Skipped = true;
            result.Message = "No UNPACKED map data under " + ws + "; skipped.";
            result.Milliseconds = clock.Elapsed.TotalMilliseconds;
            return result;
        }
        string output = String.IsNullOrEmpty(outputDirectory) ? Path.Combine(ws, "AREA_MODEL_MANIFEST") : outputDirectory;
        if (!Path.IsPathRooted(output)) output = Path.Combine(ws, output);
        output = Path.GetFullPath(output);
        string unpackedFull = Path.GetFullPath(Path.Combine(ws, "UNPACKED")).TrimEnd('\\');
        if (output.StartsWith("\\\\", StringComparison.Ordinal) || output.IndexOf(':', 2) >= 0)
            throw new InvalidDataException("Area manifest must be on a local filesystem.");
        if (output.Equals(unpackedFull, StringComparison.OrdinalIgnoreCase) || output.StartsWith(unpackedFull + "\\", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Manifest output cannot be inside the unpacked original inputs.");
        if (Directory.Exists(output)) DqixViewerStartup.NoLinks(output);
        result.OutputDirectory = output;

        SourceSnapshot snapshot = BuildSnapshot(mapRoot);
        token.ThrowIfCancellationRequested();
        int existingAreas, existingSupported, existingBlocked;
        if (ExistingMatches(output, snapshot, out existingAreas, out existingSupported, out existingBlocked))
        {
            result.Reused = true;
            result.Areas = existingAreas; result.Supported = existingSupported; result.Blocked = existingBlocked;
            result.Message = "Reused existing area manifest for " + existingAreas.ToString(CultureInfo.InvariantCulture) +
                " areas (" + existingSupported.ToString(CultureInfo.InvariantCulture) + " supported, " + existingBlocked.ToString(CultureInfo.InvariantCulture) + " blocked).";
            result.Milliseconds = clock.Elapsed.TotalMilliseconds;
            return result;
        }

        log("Building area model manifest for " + snapshot.Amdj.Count.ToString(CultureInfo.InvariantCulture) +
            " map archives from " + mapRoot);
        string temp = output + ".building-" + Guid.NewGuid().ToString("N");
        string old = null;
        try
        {
            if (File.Exists(output)) throw new InvalidDataException("Manifest output path is a file: " + output);
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            Directory.CreateDirectory(temp);
            File.WriteAllText(Path.Combine(temp, "INCOMPLETE.txt"), "Manifest build incomplete; do not consume.", new UTF8Encoding(false));

            List<AreaEntry> areas = new List<AreaEntry>();
            Dictionary<string, ModelIndexEntry> modelIndex = new Dictionary<string, ModelIndexEntry>(StringComparer.Ordinal);
            List<Receipt> receipts = new List<Receipt>();
            List<string> blockedNames = new List<string>();
            List<SharedAmblPair> sharedPairs = new List<SharedAmblPair>();
            foreach (MapFileInfo amdjInfo in snapshot.Amdj)
            {
                token.ThrowIfCancellationRequested();
                string area = Path.GetFileNameWithoutExtension(amdjInfo.Path);
                string amdjPath = amdjInfo.Path;
                string directAmblPath = Path.Combine(mapRoot, area + ".ambl");
                AreaEntry entry = new AreaEntry { Area = area, AmblPath = directAmblPath, AmdjPath = amdjPath };
                DqixAreaScenes.Archive amdj = null;
                try { amdj = DqixAreaScenes.ReadArchive(amdjPath, token); }
                catch (Exception error)
                {
                    entry.ReadFailure = "AMDJ unavailable: " + error.Message;
                    entry.Supported = false;
                    blockedNames.Add(area);
                    areas.Add(entry);
                    continue;
                }
                receipts.Add(new Receipt { Path = amdj.Path, SHA256 = amdj.SHA256 });
                DqixAreaScenes.Archive ambl = null;
                string amblPath = directAmblPath;
                string amblReason = null;
                string resolved = null;
                try { resolved = DqixAreaScenes.ResolveAmblPath(mapRoot, area, token); }
                catch (Exception error) { resolved = null; amblReason = "AMBL companion selection unavailable: " + error.Message; }
                if (!String.IsNullOrEmpty(resolved))
                {
                    amblPath = resolved;
                    try
                    {
                        ambl = DqixAreaScenes.ReadArchive(amblPath, token);
                        receipts.Add(new Receipt { Path = ambl.Path, SHA256 = ambl.SHA256 });
                    }
                    catch (Exception error) { amblReason = "AMBL companion archive unavailable: " + error.Message; }
                    if (ambl != null && !String.Equals(amblPath, directAmblPath, StringComparison.Ordinal))
                        sharedPairs.Add(new SharedAmblPair { Area = area, AmblPath = amblPath, AmblSHA256 = ambl.SHA256 });
                }
                else if (String.IsNullOrEmpty(amblReason)) amblReason = "No .ambl companion archive; BMBL groups cannot select BMDJ scripts.";
                if (ambl == null) ambl = new DqixAreaScenes.Archive();
                DqixAreaModelManifest.Result analysis = DqixAreaModelManifest.Analyze(ambl, amdj, token);
                if (!String.IsNullOrEmpty(amblReason)) analysis.Blockers.Insert(0, amblReason);
                if (!analysis.Supported) blockedNames.Add(area);
                entry.Result = analysis; entry.Amdj = amdj; entry.AmdjSHA256 = amdj.SHA256;
                entry.AmblPath = amblPath; entry.AmblSHA256 = ambl.SHA256; entry.Supported = analysis.Supported;
                areas.Add(entry);
                foreach (DqixAreaModelManifest.Declaration declaration in analysis.Declarations)
                {
                    if (declaration.Model == null) continue;
                    string hash = declaration.Model.NativeHash;
                    ModelIndexEntry indexed;
                    if (!modelIndex.TryGetValue(hash, out indexed))
                    {
                        indexed = new ModelIndexEntry { DecodedSHA256 = hash };
                        modelIndex.Add(hash, indexed);
                    }
                    if (!indexed.Names.Contains(declaration.Name)) indexed.Names.Add(declaration.Name);
                    AddModelFile(indexed, area, declaration.Model.Name, "declared", declaration.Group, declaration.Script, !String.IsNullOrEmpty(declaration.Unavailable));
                }
                foreach (DqixAreaModelManifest.MemberIdentity unattached in analysis.Unattached)
                {
                    string hash = unattached.NativeHash;
                    ModelIndexEntry indexed;
                    if (!modelIndex.TryGetValue(hash, out indexed))
                    {
                        indexed = new ModelIndexEntry { DecodedSHA256 = hash };
                        modelIndex.Add(hash, indexed);
                    }
                    string stem = unattached.Name.Substring(0, unattached.Name.Length - 6);
                    if (!indexed.Names.Contains(stem)) indexed.Names.Add(stem);
                    AddModelFile(indexed, area, unattached.Name, analysis.Supported ? "unattached" : "blocked", null, null, false);
                }
            }

            // Re-verify every surveyed archive still matches the hash recorded when it was parsed.
            foreach (Receipt receipt in receipts)
            {
                token.ThrowIfCancellationRequested();
                if (!String.Equals(HashFile(receipt.Path), receipt.SHA256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Source archive changed during manifest build: " + receipt.Path);
            }

            TotalsData totals = CalculateTotals(areas, modelIndex);
            string areaDirectory = Path.Combine(temp, "areas");
            Directory.CreateDirectory(areaDirectory);
            Dictionary<string, string> areaFiles = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (AreaEntry entry in areas)
            {
                token.ThrowIfCancellationRequested();
                if (!System.Text.RegularExpressions.Regex.IsMatch(entry.Area, "^[A-Za-z0-9_]+$"))
                    throw new InvalidDataException("Unsafe area manifest filename: " + entry.Area);
                string file = Path.Combine(areaDirectory, entry.Area + ".json");
                WriteFile(file, BuildSlice(entry, modelIndex));
                areaFiles[entry.Area] = HashFile(file);
            }
            string manifestPath = Path.Combine(temp, ManifestFile);
            string summaryPath = Path.Combine(temp, SummaryFile);
            WriteFile(manifestPath, BuildManifest(snapshot, sharedPairs, areas, modelIndex, totals));
            WriteFile(summaryPath, BuildSummary(snapshot, sharedPairs, areas, areaFiles, blockedNames, totals));
            string manifestHash = HashFile(manifestPath);
            string summaryHash = HashFile(summaryPath);
            File.Delete(Path.Combine(temp, "INCOMPLETE.txt"));
            WriteFile(Path.Combine(temp, SourceStampFile), BuildSourceStamp(snapshot, manifestHash, summaryHash, totals));

            bool movedOld = false;
            try
            {
                if (Directory.Exists(output))
                {
                    old = output + ".old-" + Guid.NewGuid().ToString("N");
                    Directory.Move(output, old);
                    movedOld = true;
                }
                Directory.Move(temp, output);
                temp = null;
            }
            catch
            {
                if (movedOld && !Directory.Exists(output) && Directory.Exists(old)) Directory.Move(old, output);
                throw;
            }
            if (movedOld && old != null) { try { Directory.Delete(old, true); } catch { } }

            result.Built = true;
            result.Areas = totals.AreasSurveyed; result.Supported = totals.SupportedAreas; result.Blocked = totals.BlockedAreas;
            result.Message = "Built area manifest for " + totals.AreasSurveyed.ToString(CultureInfo.InvariantCulture) +
                " areas (" + totals.SupportedAreas.ToString(CultureInfo.InvariantCulture) + " supported, " + totals.BlockedAreas.ToString(CultureInfo.InvariantCulture) + " blocked) in " +
                clock.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + "s.";
            result.Milliseconds = clock.Elapsed.TotalMilliseconds;
            return result;
        }
        catch
        {
            if (temp != null && Directory.Exists(temp)) { try { Directory.Delete(temp, true); } catch { } }
            throw;
        }
    }

    static SourceSnapshot BuildSnapshot(string mapRoot)
    {
        SourceSnapshot snapshot = new SourceSnapshot { MapRoot = mapRoot, MapRootRelative = RelativeMapRoot };
        snapshot.Amdj = ScanMapFiles(mapRoot, ".amdj");
        snapshot.Ambl = ScanMapFiles(mapRoot, ".ambl");
        if (snapshot.Amdj.Count <= 0 || snapshot.Amdj.Count > 2000) throw new InvalidDataException("Area discovery bounds.");
        snapshot.All.AddRange(snapshot.Amdj);
        snapshot.All.AddRange(snapshot.Ambl);
        snapshot.All.Sort(delegate(MapFileInfo left, MapFileInfo right) { return StringComparer.Ordinal.Compare(left.Name, right.Name); });
        StringBuilder text = new StringBuilder();
        StringBuilder legacy = new StringBuilder();
        foreach (MapFileInfo file in snapshot.All)
        {
            snapshot.TotalBytes += file.Length;
            text.Append(file.Name).Append('|').Append(file.Length.ToString(CultureInfo.InvariantCulture)).Append('|').Append(HashFile(file.Path)).Append('\n');
            legacy.Append(file.Name).Append('|').Append(file.Length.ToString(CultureInfo.InvariantCulture)).Append('|').Append(file.Ticks.ToString(CultureInfo.InvariantCulture)).Append('\n');
        }
        snapshot.Stamp = HashText(text.ToString());
        snapshot.LegacyStamp = HashText(legacy.ToString());
        return snapshot;
    }

    static List<MapFileInfo> ScanMapFiles(string mapRoot, string extension)
    {
        List<MapFileInfo> files = new List<MapFileInfo>();
        foreach (string path in Directory.GetFiles(mapRoot))
        {
            if (!String.Equals(Path.GetExtension(path), extension, StringComparison.OrdinalIgnoreCase)) continue;
            FileInfo info = new FileInfo(path);
            if (!info.Exists) continue;
            files.Add(new MapFileInfo { Path = path, Name = info.Name, Length = info.Length, Ticks = info.LastWriteTimeUtc.Ticks });
        }
        files.Sort(delegate(MapFileInfo left, MapFileInfo right)
        {
            int byStem = StringComparer.Ordinal.Compare(Path.GetFileNameWithoutExtension(left.Path), Path.GetFileNameWithoutExtension(right.Path));
            return byStem != 0 ? byStem : StringComparer.Ordinal.Compare(left.Name, right.Name);
        });
        return files;
    }

    static bool ExistingMatches(string output, SourceSnapshot snapshot, out int areas, out int supported, out int blocked)
    {
        areas = supported = blocked = 0;
        try
        {
            if (!Directory.Exists(output)) return false;
            if (File.Exists(Path.Combine(output, "INCOMPLETE.txt"))) return false;
            string stampPath = Path.Combine(output, SourceStampFile);
            if (!File.Exists(stampPath)) return false;
            Dictionary<string, object> stamp = ReadJsonObject(stampPath);
            if (stamp == null || IntValue(stamp, "SchemaVersion") != 1 || StringValue(stamp, "Version") != DqixAreaModelManifest.Version) return false;
            string storedMapRoot = StringValue(stamp, "MapRoot");
            string storedStamp = StringValue(stamp, "Stamp");
            bool relativeRoot = !String.IsNullOrEmpty(storedMapRoot) && !Path.IsPathRooted(storedMapRoot) &&
                String.Equals(storedMapRoot.Replace((char)92, '/').TrimEnd('/'), snapshot.MapRootRelative, StringComparison.OrdinalIgnoreCase);
            bool legacyAbsoluteRoot = !String.IsNullOrEmpty(storedMapRoot) && Path.IsPathRooted(storedMapRoot) &&
                String.Equals(Path.GetFullPath(storedMapRoot), snapshot.MapRoot, StringComparison.OrdinalIgnoreCase);
            if (!relativeRoot && !legacyAbsoluteRoot) return false;
            if (!String.Equals(storedStamp, snapshot.Stamp, StringComparison.Ordinal) &&
                !(legacyAbsoluteRoot && String.Equals(storedStamp, snapshot.LegacyStamp, StringComparison.Ordinal))) return false;
            if (IntValue(stamp, "AmdjCount") != snapshot.Amdj.Count || IntValue(stamp, "AmblCount") != snapshot.Ambl.Count) return false;
            string manifest = Path.Combine(output, ManifestFile);
            string summary = Path.Combine(output, SummaryFile);
            string areaDir = Path.Combine(output, "areas");
            if (!File.Exists(manifest) || !File.Exists(summary) || !Directory.Exists(areaDir)) return false;
            Dictionary<string, object> summaryObject = ReadJsonObject(summary);
            if (summaryObject == null || IntValue(summaryObject, "SchemaVersion") != 1 || StringValue(summaryObject, "Version") != DqixAreaModelManifest.Version) return false;
            object receiptsValue;
            Dictionary<string, object> receipts = summaryObject.TryGetValue("AreaFiles", out receiptsValue) ? receiptsValue as Dictionary<string, object> : null;
            if (receipts == null) return false;
            int stampAreas = IntValue(stamp, "Areas");
            if (stampAreas < 0 || receipts.Count != stampAreas) return false;
            // Hash the manifest, summary and every area file in parallel; the same files and hashes
            // are checked, only the reading overlaps instead of hashing 669 files one after another.
            List<string> checkPaths = new List<string> { manifest, summary };
            List<string> checkExpected = new List<string> { StringValue(stamp, "ManifestSHA256"), StringValue(stamp, "SummarySHA256") };
            foreach (KeyValuePair<string, object> receipt in receipts)
            {
                string area = receipt.Key;
                string expectedHash = receipt.Value as string;
                if (String.IsNullOrEmpty(area) || !System.Text.RegularExpressions.Regex.IsMatch(area, "^[A-Za-z0-9_]+$")) return false;
                if (expectedHash == null || expectedHash.Length != 64) return false;
                string file = Path.Combine(areaDir, area + ".json");
                if (!File.Exists(file)) return false;
                checkPaths.Add(file); checkExpected.Add(expectedHash);
            }
            string[] actualHashes = new string[checkPaths.Count];
            Action<int> hashOne = delegate(int i) { actualHashes[i] = HashFile(checkPaths[i]); };
            if (checkPaths.Count >= 2)
            {
                var options = new System.Threading.Tasks.ParallelOptions();
                options.MaxDegreeOfParallelism = Math.Min(8, Environment.ProcessorCount);
                System.Threading.Tasks.Parallel.For(0, checkPaths.Count, options, hashOne);
            }
            else hashOne(0);
            for (int i = 0; i < checkPaths.Count; i++)
                if (!String.Equals(actualHashes[i], checkExpected[i], StringComparison.OrdinalIgnoreCase)) return false;
            areas = stampAreas; supported = IntValue(stamp, "Supported"); blocked = IntValue(stamp, "Blocked");
            if (supported < 0 || blocked < 0 || supported + blocked != areas) return false;
            return true;
        }
        catch { return false; }
    }

    static TotalsData CalculateTotals(List<AreaEntry> areas, Dictionary<string, ModelIndexEntry> modelIndex)
    {
        TotalsData totals = new TotalsData();
        totals.AreasSurveyed = areas.Count;
        foreach (AreaEntry entry in areas)
        {
            if (entry.Supported) totals.SupportedAreas++;
            if (entry.Result == null) continue;
            DqixAreaModelManifest.Result analysis = entry.Result;
            totals.Declarations += analysis.Declarations.Count;
            foreach (DqixAreaModelManifest.Declaration declaration in analysis.Declarations)
            {
                if (declaration.Kind == "model") totals.DeclaredModels++;
                else if (declaration.Kind == "package") totals.DeclaredPackages++;
                else totals.DeclaredCollisions++;
                if (declaration.Kind != "collision" && declaration.Model == null) totals.MissingModelMembers++;
                if (!String.IsNullOrEmpty(declaration.Unavailable)) totals.UnavailableRecords++;
            }
            totals.Placements6F += analysis.Placements6F;
            totals.PlacementPairs73 += analysis.PlacementPairs73;
            foreach (DqixAreaScenes.Member member in entry.Amdj.Members.Values)
                if (member.Name.EndsWith(".nsbmd", StringComparison.Ordinal)) totals.StoredModels++;
            totals.UnattachedModels += analysis.Unattached.Count;
        }
        totals.BlockedAreas = totals.AreasSurveyed - totals.SupportedAreas;
        totals.PlacementTotal = totals.Placements6F + totals.PlacementPairs73;
        totals.DeclaredStoredModels = totals.DeclaredModels + totals.DeclaredPackages - totals.MissingModelMembers;
        totals.UniqueModelHashes = modelIndex.Count;
        foreach (ModelIndexEntry indexed in modelIndex.Values)
        {
            HashSet<string> mapAreas = new HashSet<string>(StringComparer.Ordinal);
            foreach (MapFileEntry file in indexed.MapFiles) mapAreas.Add(file.Area);
            if (mapAreas.Count > 1) totals.SharedModelHashes++;
        }
        return totals;
    }

    static void AddModelFile(ModelIndexEntry index, string area, string memberName, string status, string group, string script, bool unavailable)
    {
        string key = area + "|" + memberName;
        MapFileEntry file;
        if (!index.ByKey.TryGetValue(key, out file))
        {
            file = new MapFileEntry { Area = area, MemberName = memberName, Status = status, Unavailable = unavailable };
            index.ByKey.Add(key, file);
            index.MapFiles.Add(file);
        }
        if (!String.IsNullOrEmpty(group) && !file.Groups.Contains(group)) file.Groups.Add(group);
        if (!String.IsNullOrEmpty(script) && !file.Scripts.Contains(script)) file.Scripts.Add(script);
    }

    static string HashText(string text)
    {
        using (SHA256 sha = SHA256.Create())
            return Hex(sha.ComputeHash(Encoding.UTF8.GetBytes(text)));
    }
    static string HashFile(string path)
    {
        using (SHA256 sha = SHA256.Create())
        using (FileStream input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            return Hex(sha.ComputeHash(input));
    }
    static string Hex(byte[] bytes)
    {
        return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
    }
    static Dictionary<string, object> ReadJsonObject(string path)
    {
        System.Web.Script.Serialization.JavaScriptSerializer serializer = new System.Web.Script.Serialization.JavaScriptSerializer();
        serializer.MaxJsonLength = 64 * 1024 * 1024;
        serializer.RecursionLimit = 32;
        string text = File.ReadAllText(path, Encoding.UTF8);
        if (text.Length > 0 && text[0] == '\ufeff') text = text.Substring(1);
        return serializer.DeserializeObject(text) as Dictionary<string, object>;
    }
    static string StringValue(Dictionary<string, object> map, string key)
    {
        object value;
        if (map != null && map.TryGetValue(key, out value) && value is string) return (string)value;
        return null;
    }
    static int IntValue(Dictionary<string, object> map, string key)
    {
        object value;
        if (map == null || !map.TryGetValue(key, out value) || value == null) return -1;
        return Convert.ToInt32(value, CultureInfo.InvariantCulture);
    }

    static JsonText BuildSlice(AreaEntry entry, Dictionary<string, ModelIndexEntry> modelIndex)
    {
        JsonText json = new JsonText();
        json.BeginObject()
            .PropInt("SchemaVersion", 1)
            .PropString("Version", DqixAreaModelManifest.Version)
            .PropString("AssociationBasis", DqixAreaModelManifest.AssociationBasis)
            .Prop("Area");
        WriteArea(json, entry);
        json.Prop("ModelIndex").BeginArray();
        HashSet<string> hashes = new HashSet<string>(StringComparer.Ordinal);
        if (entry.Result != null)
        {
            foreach (DqixAreaModelManifest.Declaration declaration in entry.Result.Declarations)
                if (declaration.Model != null) hashes.Add(declaration.Model.NativeHash);
            foreach (DqixAreaModelManifest.MemberIdentity unattached in entry.Result.Unattached) hashes.Add(unattached.NativeHash);
        }
        List<string> ordered = new List<string>(hashes);
        ordered.Sort(StringComparer.Ordinal);
        foreach (string hash in ordered)
        {
            ModelIndexEntry indexed;
            if (!modelIndex.TryGetValue(hash, out indexed)) throw new InvalidDataException("Missing model index hash: " + hash);
            WriteModelIndexEntry(json, indexed);
        }
        json.EndArray().EndObject();
        return json;
    }

    static JsonText BuildManifest(SourceSnapshot snapshot, List<SharedAmblPair> sharedPairs, List<AreaEntry> areas, Dictionary<string, ModelIndexEntry> modelIndex, TotalsData totals)
    {
        JsonText json = new JsonText();
        json.BeginObject()
            .PropInt("SchemaVersion", 1)
            .PropString("Version", DqixAreaModelManifest.Version)
            .PropString("DecompCommit", DecompCommit)
            .PropString("AssociationBasis", DqixAreaModelManifest.AssociationBasis)
            .Prop("Sources");
        WriteSources(json, snapshot, sharedPairs);
        json.Prop("Totals"); WriteTotals(json, totals);
        json.Prop("ModelIndex").BeginArray();
        List<ModelIndexEntry> indexed = new List<ModelIndexEntry>(modelIndex.Values);
        indexed.Sort(delegate(ModelIndexEntry left, ModelIndexEntry right) { return StringComparer.Ordinal.Compare(left.DecodedSHA256, right.DecodedSHA256); });
        foreach (ModelIndexEntry entry in indexed) WriteModelIndexEntry(json, entry);
        json.EndArray().Prop("Areas").BeginArray();
        foreach (AreaEntry entry in areas) WriteArea(json, entry);
        json.EndArray().Prop("Limitations").BeginArray()
            .StringValue("Declaration scan only: conversion, geometry assembly, texture decoding and placement transforms stay in DqixAreaScenes.Load.")
            .StringValue("Malformed content is recorded as blockers/unavailable records instead of aborting the survey.")
            .StringValue("Ambiguous bank selection is recorded as an unavailable record (the loader raises InvalidOperationException there).")
            .StringValue("Placements keep key/resource/parent/visibility/truncated position and the resolved declared name; scale and rotation arguments are validated with the loader rules but not retained.")
            .StringValue("No name-similarity heuristics: cross-archive/shared members (ats_*, shared banks, .chr/.mse models) stay explicitly outside this declaration association.")
            .EndArray().EndObject();
        return json;
    }

    static JsonText BuildSummary(SourceSnapshot snapshot, List<SharedAmblPair> sharedPairs, List<AreaEntry> areas, Dictionary<string, string> areaFiles, List<string> blockedNames, TotalsData totals)
    {
        JsonText json = new JsonText();
        json.BeginObject()
            .PropInt("SchemaVersion", 1)
            .PropString("Version", DqixAreaModelManifest.Version)
            .PropString("DecompCommit", DecompCommit)
            .PropString("AssociationBasis", DqixAreaModelManifest.AssociationBasis)
            .Prop("Sources");
        WriteSources(json, snapshot, sharedPairs);
        json.Prop("Totals"); WriteTotals(json, totals);
        json.Prop("BlockedAreas").BeginArray();
        foreach (string blocked in blockedNames) json.StringValue(blocked);
        json.EndArray().Prop("AreaFiles").BeginObject();
        foreach (AreaEntry entry in areas)
        {
            string hash;
            if (areaFiles.TryGetValue(entry.Area, out hash)) json.PropString(entry.Area, hash);
        }
        json.EndObject().Prop("Areas").BeginArray();
        foreach (AreaEntry entry in areas)
        {
            json.BeginObject()
                .PropString("Area", entry.Area)
                .PropBool("Supported", entry.Supported)
                .Prop("Counts");
            WriteCounts(json, entry);
            json.Prop("Groups").BeginArray();
            if (entry.Result != null) foreach (DqixAreaModelManifest.GroupRecord group in entry.Result.Groups) json.StringValue(group.Name);
            json.EndArray().Prop("Blockers").BeginArray();
            if (entry.Result == null) { if (!String.IsNullOrEmpty(entry.ReadFailure)) json.StringValue(entry.ReadFailure); }
            else foreach (string blocker in entry.Result.Blockers) json.StringValue(blocker);
            json.EndArray().EndObject();
        }
        json.EndArray().EndObject();
        return json;
    }

    static JsonText BuildSourceStamp(SourceSnapshot snapshot, string manifestHash, string summaryHash, TotalsData totals)
    {
        JsonText json = new JsonText();
        json.BeginObject()
            .PropInt("SchemaVersion", 1)
            .PropString("Version", DqixAreaModelManifest.Version)
            .PropString("MapRoot", snapshot.MapRootRelative)
            .PropInt("AmdjCount", snapshot.Amdj.Count)
            .PropInt("AmblCount", snapshot.Ambl.Count)
            .PropInt("FileCount", snapshot.All.Count)
            .PropLong("TotalBytes", snapshot.TotalBytes)
            .PropString("Stamp", snapshot.Stamp)
            .PropString("ManifestSHA256", manifestHash)
            .PropString("SummarySHA256", summaryHash)
            .PropInt("Areas", totals.AreasSurveyed)
            .PropInt("Supported", totals.SupportedAreas)
            .PropInt("Blocked", totals.BlockedAreas)
            .EndObject();
        return json;
    }

    static string RelativeMapFile(string path)
    {
        if (String.IsNullOrEmpty(path)) return path ?? "";
        return RelativeMapRoot + "/" + Path.GetFileName(path);
    }

    static void WriteSources(JsonText json, SourceSnapshot snapshot, List<SharedAmblPair> sharedPairs)
    {
        HashSet<string> amdj = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> ambl = new HashSet<string>(StringComparer.Ordinal);
        foreach (MapFileInfo file in snapshot.Amdj) amdj.Add(Path.GetFileNameWithoutExtension(file.Path));
        foreach (MapFileInfo file in snapshot.Ambl) ambl.Add(Path.GetFileNameWithoutExtension(file.Path));
        List<string> unpairedAmdj = new List<string>();
        foreach (MapFileInfo file in snapshot.Amdj) { string name = Path.GetFileNameWithoutExtension(file.Path); if (!ambl.Contains(name)) unpairedAmdj.Add(name); }
        List<string> unpairedAmbl = new List<string>();
        foreach (MapFileInfo file in snapshot.Ambl) { string name = Path.GetFileNameWithoutExtension(file.Path); if (!amdj.Contains(name)) unpairedAmbl.Add(name); }
        json.BeginObject()
            .PropString("MapRoot", snapshot.MapRootRelative)
            .PropInt("AmdjCount", snapshot.Amdj.Count)
            .PropInt("AmblCount", snapshot.Ambl.Count)
            .PropInt("PairedCount", snapshot.Amdj.Count - unpairedAmdj.Count)
            .PropStringArray("UnpairedAmdj", unpairedAmdj)
            .PropStringArray("UnpairedAmbl", unpairedAmbl)
            .Prop("SharedAmblPairs").BeginArray();
        foreach (SharedAmblPair pair in sharedPairs)
            json.BeginObject().PropString("Area", pair.Area).PropString("AmblPath", RelativeMapFile(pair.AmblPath)).PropString("AmblSHA256", pair.AmblSHA256).EndObject();
        json.EndArray().EndObject();
    }

    static void WriteTotals(JsonText json, TotalsData totals)
    {
        json.BeginObject()
            .PropInt("AreasSurveyed", totals.AreasSurveyed)
            .PropInt("SupportedAreas", totals.SupportedAreas)
            .PropInt("BlockedAreas", totals.BlockedAreas)
            .PropInt("Declarations", totals.Declarations)
            .PropInt("DeclaredModels", totals.DeclaredModels)
            .PropInt("DeclaredPackages", totals.DeclaredPackages)
            .PropInt("DeclaredCollisions", totals.DeclaredCollisions)
            .PropInt("MissingModelMembers", totals.MissingModelMembers)
            .PropInt("UnavailableRecords", totals.UnavailableRecords)
            .PropInt("Placements6F", totals.Placements6F)
            .PropInt("PlacementPairs73", totals.PlacementPairs73)
            .PropInt("PlacementTotal", totals.PlacementTotal)
            .PropInt("StoredModels", totals.StoredModels)
            .PropInt("DeclaredStoredModels", totals.DeclaredStoredModels)
            .PropInt("UnattachedModels", totals.UnattachedModels)
            .PropInt("UniqueModelHashes", totals.UniqueModelHashes)
            .PropInt("SharedModelHashes", totals.SharedModelHashes)
            .EndObject();
    }

    static void WriteArea(JsonText json, AreaEntry entry)
    {
        json.BeginObject()
            .PropString("Area", entry.Area)
            .PropString("AmblPath", RelativeMapFile(entry.AmblPath))
            .PropString("AmdjPath", RelativeMapFile(entry.AmdjPath))
            .PropString("AmblSHA256", entry.AmblSHA256)
            .PropString("AmdjSHA256", entry.AmdjSHA256)
            .PropBool("Supported", entry.Supported);
        if (entry.Result == null)
        {
            json.Prop("Groups").BeginArray().EndArray()
                .Prop("Banks").BeginArray().EndArray()
                .Prop("Scripts").BeginArray().EndArray()
                .Prop("Declarations").BeginArray().EndArray()
                .Prop("Unattached").BeginArray().EndArray()
                .Prop("Blockers").BeginArray().StringValue(entry.ReadFailure).EndArray()
                .PropNull("Counts").EndObject();
            return;
        }
        DqixAreaModelManifest.Result analysis = entry.Result;
        json.Prop("Groups").BeginArray();
        foreach (DqixAreaModelManifest.GroupRecord group in analysis.Groups)
            json.BeginObject().PropString("Name", group.Name).PropDouble("X", group.X).PropDouble("Y", group.Y).PropDouble("Z", group.Z)
                .PropStringArray("Scripts", group.Scripts).EndObject();
        json.EndArray().Prop("Banks").BeginArray();
        foreach (DqixAreaModelManifest.BankRecord bank in analysis.Banks)
            WriteBank(json, bank);
        json.EndArray().Prop("Scripts").BeginArray();
        foreach (DqixAreaModelManifest.ScriptRecord script in analysis.Scripts)
        {
            json.BeginObject().PropString("Name", script.Name).PropString("SHA256", script.MemberSHA256)
                .PropStringArray("MatchedGroups", script.MatchedGroups)
                .PropStringArray("Names", script.Names)
                .PropInt("PlacementCount", script.Placements.Count)
                .Prop("Placements").BeginArray();
            foreach (DqixAreaModelManifest.PlacementRecord placement in script.Placements)
                json.BeginObject().PropInt("Key", placement.Key).PropInt("Resource", placement.Resource)
                    .PropString("ResourceName", placement.ResourceName).PropInt("Parent", placement.Parent)
                    .PropInt("Flags", placement.Flags).PropDouble("X", placement.X).PropDouble("Y", placement.Y).PropDouble("Z", placement.Z).EndObject();
            json.EndArray().PropStringArray("Blockers", script.Blockers).EndObject();
        }
        json.EndArray().Prop("Declarations").BeginArray();
        foreach (DqixAreaModelManifest.Declaration declaration in analysis.Declarations)
        {
            json.BeginObject().PropString("Group", declaration.Group).PropString("Script", declaration.Script)
                .PropInt("Key", declaration.Key).PropString("Name", declaration.Name).PropString("Kind", declaration.Kind)
                .PropInt("Flags", declaration.Flags).PropInt("Mask", declaration.Mask).Prop("Member");
            WriteIdentity(json, declaration.Model);
            json.PropBool("NativeModelValid", declaration.NativeModelValid)
                .PropString("Unavailable", String.IsNullOrEmpty(declaration.Unavailable) ? null : declaration.Unavailable)
                .PropIntArray("PlacementKeys", declaration.PlacementKeys)
                .Prop("Companions").BeginArray();
            foreach (DqixAreaModelManifest.Companion companion in declaration.Companions)
            {
                json.BeginObject().PropString("Extension", companion.Extension).PropInt("Flag", companion.Flag).PropInt("Slot", companion.Slot)
                    .PropBool("Stored", companion.Member != null);
                if (companion.Member == null)
                    json.PropNull("Index").PropNull("StoredSHA256").PropNull("DecodedSHA256").PropNull("Signature");
                else
                    json.PropInt("Index", companion.Member.Index).PropString("StoredSHA256", companion.Member.StoredHash)
                        .PropString("DecodedSHA256", companion.Member.NativeHash).PropString("Signature", companion.Member.Signature);
                json.EndObject();
            }
            json.EndArray().EndObject();
        }
        json.EndArray().Prop("Unattached").BeginArray();
        foreach (DqixAreaModelManifest.MemberIdentity unattached in analysis.Unattached) WriteIdentity(json, unattached);
        json.EndArray().PropStringArray("Blockers", analysis.Blockers).Prop("Counts");
        WriteCounts(json, entry);
        json.EndObject();
    }

    static void WriteCounts(JsonText json, AreaEntry entry)
    {
        if (entry.Result == null) { json.NullValue(); return; }
        DqixAreaModelManifest.Result analysis = entry.Result;
        int models = 0, packages = 0, collisions = 0, missing = 0, unavailable = 0, links = 0;
        foreach (DqixAreaModelManifest.Declaration declaration in analysis.Declarations)
        {
            links += declaration.PlacementKeys.Count;
            if (declaration.Kind == "model") models++;
            else if (declaration.Kind == "package") packages++;
            else collisions++;
            if (declaration.Kind != "collision" && declaration.Model == null) missing++;
            if (!String.IsNullOrEmpty(declaration.Unavailable)) unavailable++;
        }
        int matched = 0, stored = 0, scripts = 0;
        foreach (DqixAreaModelManifest.ScriptRecord script in analysis.Scripts) if (script.Matched) matched++;
        foreach (DqixAreaScenes.Member member in entry.Amdj.Members.Values)
        {
            if (member.Name.EndsWith(".nsbmd", StringComparison.Ordinal)) stored++;
            if (member.Name.EndsWith(".bmdj", StringComparison.Ordinal)) scripts++;
        }
        json.BeginObject()
            .PropInt("BmdjScripts", scripts).PropInt("MatchedScripts", matched)
            .PropInt("Declarations", analysis.Declarations.Count).PropInt("Models", models).PropInt("Packages", packages).PropInt("Collisions", collisions)
            .PropInt("MissingModelMembers", missing).PropInt("UnavailableRecords", unavailable).PropInt("PlacementLinks", links)
            .PropInt("Placements6F", analysis.Placements6F).PropInt("PlacementPairs73", analysis.PlacementPairs73).PropInt("PlacementTotal", analysis.PlacementTotal)
            .PropInt("StoredModels", stored).PropInt("UnattachedModels", analysis.Unattached.Count).EndObject();
    }

    static void WriteBank(JsonText json, DqixAreaModelManifest.BankRecord bank)
    {
        string storedName = String.IsNullOrEmpty(bank.StoredName) ? bank.Name : bank.StoredName;
        json.BeginObject().PropString("Name", bank.Name).PropString("StoredName", storedName).PropBool("Aliased", bank.Aliased).PropBool("Stored", bank.Member != null);
        if (bank.Member == null) json.PropNull("Index").PropNull("StoredSHA256").PropNull("DecodedSHA256").PropNull("Signature");
        else json.PropInt("Index", bank.Member.Index).PropString("StoredSHA256", bank.Member.StoredHash)
            .PropString("DecodedSHA256", bank.Member.NativeHash).PropString("Signature", bank.Member.Signature);
        json.EndObject();
    }

    static void WriteIdentity(JsonText json, DqixAreaModelManifest.MemberIdentity identity)
    {
        if (identity == null) { json.NullValue(); return; }
        json.BeginObject().PropString("Name", identity.Name).PropInt("Index", identity.Index).PropInt("Offset", identity.Offset)
            .PropInt("StoredLength", identity.StoredLength).PropString("StoredSHA256", identity.StoredHash)
            .PropString("DecodedSHA256", identity.NativeHash).PropString("Signature", identity.Signature).EndObject();
    }

    static void WriteModelIndexEntry(JsonText json, ModelIndexEntry entry)
    {
        json.BeginObject().PropString("DecodedSHA256", entry.DecodedSHA256).PropStringArray("Names", entry.Names).Prop("MapFiles").BeginArray();
        foreach (MapFileEntry file in entry.MapFiles)
        {
            json.BeginObject().PropString("Area", file.Area).PropString("MemberName", file.MemberName).PropString("Status", file.Status)
                .PropBool("Unavailable", file.Unavailable).PropStringArray("Groups", file.Groups).PropStringArray("Scripts", file.Scripts).EndObject();
        }
        json.EndArray().EndObject();
    }

    static void WriteFile(string path, JsonText json)
    {
        File.WriteAllText(path, json.Text, new UTF8Encoding(false));
    }
}

sealed class JsonText
{
    readonly StringBuilder sb = new StringBuilder(65536);
    readonly Stack<bool> stack = new Stack<bool>();
    bool afterName;

    void WriteString(string value)
    {
        sb.Append('"');
        foreach (char c in value)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\b': sb.Append("\\b"); break;
                case '\f': sb.Append("\\f"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    else sb.Append(c);
                    break;
            }
        }
        sb.Append('"');
    }
    void Comma()
    {
        if (stack.Count == 0) return;
        bool hadValue = stack.Pop();
        if (hadValue) sb.Append(',');
        stack.Push(true);
    }
    void BeforeValue()
    {
        if (afterName) { afterName = false; return; }
        Comma();
    }
    public JsonText BeginObject() { BeforeValue(); sb.Append('{'); stack.Push(false); return this; }
    public JsonText EndObject() { sb.Append('}'); stack.Pop(); return this; }
    public JsonText BeginArray() { BeforeValue(); sb.Append('['); stack.Push(false); return this; }
    public JsonText EndArray() { sb.Append(']'); stack.Pop(); return this; }
    public JsonText Prop(string name) { Comma(); WriteString(name); sb.Append(':'); afterName = true; return this; }
    public JsonText StringValue(string value) { BeforeValue(); if (value == null) sb.Append("null"); else WriteString(value); return this; }
    public JsonText PropString(string name, string value) { return Prop(name).StringValue(value); }
    public JsonText NumberValue(long value) { BeforeValue(); sb.Append(value.ToString(CultureInfo.InvariantCulture)); return this; }
    public JsonText PropInt(string name, int value) { return Prop(name).NumberValue((long)value); }
    public JsonText PropLong(string name, long value) { return Prop(name).NumberValue(value); }
    public JsonText PropDouble(string name, double value)
    {
        Prop(name).BeforeValue();
        if (Double.IsNaN(value) || Double.IsInfinity(value)) throw new InvalidDataException("Nonfinite manifest number.");
        sb.Append(value.ToString("R", CultureInfo.InvariantCulture));
        return this;
    }
    public JsonText PropBool(string name, bool value) { Prop(name).BeforeValue(); sb.Append(value ? "true" : "false"); return this; }
    public JsonText PropNull(string name) { Prop(name).NullValue(); return this; }
    public JsonText NullValue() { BeforeValue(); sb.Append("null"); return this; }
    public JsonText PropStringArray(string name, IEnumerable<string> values)
    {
        Prop(name).BeginArray();
        if (values != null) foreach (string value in values) StringValue(value);
        return EndArray();
    }
    public JsonText PropIntArray(string name, IEnumerable<int> values)
    {
        Prop(name).BeginArray();
        if (values != null) foreach (int value in values) NumberValue((long)value);
        return EndArray();
    }
    public string Text { get { return sb.ToString(); } }
}
