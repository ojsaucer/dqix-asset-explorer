using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

/// <summary>
/// Platform-neutral area-bank index. It records only links proved by the map archives: a model
/// declaration in an area script, membership in that area's AMDJ archive, and the stored AMBL
/// member order. Texture decoding and model mutation remain the caller's responsibility.
/// </summary>
public sealed class DqixAreaBankChainCore
{
    public sealed class Binding
    {
        public string Area, Model, Bank, Rule, Note;
        public int Mask, CandidateCount;
        public bool Resolved { get { return !String.IsNullOrEmpty(Bank) && String.IsNullOrEmpty(Note); } }
    }

    public sealed class Bank
    {
        public string Area, Name, MemberName, ArchivePath;
        public int ArchiveIndex, Offset, StoredLength;
    }

    readonly Dictionary<string, Binding> byModel = new Dictionary<string, Binding>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, string> memberAreas = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> sharedMembers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, List<Bank>> banksByArea = new Dictionary<string, List<Bank>>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, string> areaAmblPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, byte[]> bankByteCache = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

    public string MapRoot { get; private set; }
    public int AreaCount { get; private set; }
    public int ArchivePairs { get; private set; }
    public int DeclarationCount { get; private set; }

    public static string MapRootOf(string workspace)
    {
        if (String.IsNullOrWhiteSpace(workspace)) return null;
        string root = Path.GetFullPath(workspace);
        var candidates = new List<string>
        {
            Path.Combine(root, "data", "data", "map"),
            Path.Combine(root, "UNPACKED", "data", "data", "map")
        };
        try
        {
            string[] folders = Directory.GetDirectories(root);
            Array.Sort(folders, StringComparer.OrdinalIgnoreCase);
            foreach (string folder in folders)
            {
                candidates.Add(Path.Combine(folder, "data", "data", "map"));
                candidates.Add(Path.Combine(folder, "UNPACKED", "data", "data", "map"));
                candidates.Add(Path.Combine(folder, "data", "data", "map", "map"));
            }
        }
        catch (IOException) { }
        foreach (string candidate in candidates)
            try { if (Directory.Exists(candidate) && Directory.GetFiles(candidate, "*.ambl", SearchOption.TopDirectoryOnly).Length > 0) return candidate; }
            catch (IOException) { }
        return null;
    }

    DqixAreaBankChainCore(string mapRoot) { MapRoot = mapRoot; }

    public static DqixAreaBankChainCore Read(string mapRoot, CancellationToken token)
    {
        if (String.IsNullOrWhiteSpace(mapRoot)) throw new ArgumentException("Map root is required.", nameof(mapRoot));
        string root = Path.GetFullPath(mapRoot);
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException(root);
        var index = new DqixAreaBankChainCore(root);
        string[] amblFiles = Directory.GetFiles(root, "*.ambl", SearchOption.TopDirectoryOnly);
        Array.Sort(amblFiles, StringComparer.Ordinal);
        foreach (string amblPath in amblFiles)
        {
            token.ThrowIfCancellationRequested();
            string area = Path.GetFileNameWithoutExtension(amblPath);
            string amdjPath = Path.ChangeExtension(amblPath, ".amdj");
            if (!File.Exists(amdjPath)) continue;
            index.ScanArea(area, amblPath, amdjPath, token);
        }

        // Variant AMDJ files such as O00a/O00b share an AMBL only when its BMBL group names
        // the variant. ResolveAmblPath performs that exact content check.
        string[] variants = Directory.GetFiles(root, "*.amdj", SearchOption.TopDirectoryOnly);
        Array.Sort(variants, StringComparer.Ordinal);
        foreach (string amdjPath in variants)
        {
            token.ThrowIfCancellationRequested();
            string area = Path.GetFileNameWithoutExtension(amdjPath);
            if (File.Exists(Path.ChangeExtension(amdjPath, ".ambl"))) continue;
            string amblPath = DqixAreaArchiveReader.ResolveAmblPath(root, area, token);
            if (String.IsNullOrEmpty(amblPath)) continue;
            index.ScanArea(area, amblPath, amdjPath, token);
        }
        return index;
    }

    void ScanArea(string area, string amblPath, string amdjPath, CancellationToken token)
    {
        if (AreaCount >= 4096) return;
        try
        {
            var ambl = DqixAreaArchiveReader.ReadArchive(amblPath, token);
            var amdj = DqixAreaArchiveReader.ReadArchive(amdjPath, token);
            var result = DqixAreaModelManifestCore.Analyze(ambl, amdj, token);
            AreaCount++;
            ArchivePairs++;
            areaAmblPaths[area] = amblPath;

            var namesByScript = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var script in result.Scripts) namesByScript[script.Name] = script.Names;
            foreach (var declaration in result.Declarations)
            {
                if (declaration.Kind != "model" || String.IsNullOrEmpty(declaration.Name)) continue;
                DeclarationCount++;
                var binding = new Binding { Area = area, Model = declaration.Name, Mask = declaration.Mask,
                    Rule = declaration.Mask == 0 ? "zone-chain" : "record-mask" };
                if (!String.IsNullOrEmpty(declaration.Unavailable)) binding.Note = declaration.Unavailable;
                else if (declaration.Mask != 0)
                {
                    List<string> scriptNames;
                    namesByScript.TryGetValue(declaration.Script ?? "", out scriptNames);
                    var candidates = new List<string>();
                    for (int bit = 0; bit < 8 && String.IsNullOrEmpty(binding.Note); bit++)
                    {
                        if ((declaration.Mask & (1 << bit)) == 0) continue;
                        if (scriptNames == null || bit >= scriptNames.Count) { binding.Note = "mask bit has no BMDJ bank name"; break; }
                        var matches = result.Banks.FindAll(b => b.Name.Contains(scriptNames[bit]));
                        if (matches.Count != 1) { binding.Note = matches.Count == 0 ? "no stored bank matches BMDJ name" : "several stored banks match BMDJ name"; break; }
                        if (!candidates.Contains(matches[0].Name)) candidates.Add(matches[0].Name);
                    }
                    binding.CandidateCount = candidates.Count;
                    if (String.IsNullOrEmpty(binding.Note) && candidates.Count == 1) binding.Bank = candidates[0];
                    else if (String.IsNullOrEmpty(binding.Note)) binding.Note = candidates.Count == 0 ? "no bank selected by record mask" : "record mask selects several banks";
                }
                AddBinding(binding);
            }

            var storedBanks = ambl.Members.Values
                .Where(m => m.Name.EndsWith(".nsbtx", StringComparison.OrdinalIgnoreCase))
                .OrderBy(m => m.Index).ToList();
            var areaBanks = new List<Bank>(storedBanks.Count);
            foreach (var member in storedBanks)
                areaBanks.Add(new Bank { Area = area, Name = Path.GetFileNameWithoutExtension(member.Name), MemberName = member.Name,
                    ArchivePath = amblPath, ArchiveIndex = member.Index, Offset = member.Offset, StoredLength = member.StoredLength });
            banksByArea[area] = areaBanks;

            foreach (var member in amdj.Members.Values)
            {
                if (!member.Name.EndsWith(".nsbmd", StringComparison.OrdinalIgnoreCase)) continue;
                string model = Path.GetFileNameWithoutExtension(member.Name);
                if (String.IsNullOrEmpty(model)) continue;
                string existing;
                if (memberAreas.TryGetValue(model, out existing))
                {
                    if (!String.Equals(existing, area, StringComparison.OrdinalIgnoreCase)) sharedMembers.Add(model);
                }
                else memberAreas.Add(model, area);
            }
        }
        catch (IOException) { }
        catch (NotSupportedException) { }
        catch (InvalidDataException) { }
    }

    void AddBinding(Binding binding)
    {
        Binding existing;
        if (!byModel.TryGetValue(binding.Model, out existing)) { byModel.Add(binding.Model, binding); return; }
        if (existing.Resolved && binding.Resolved && String.Equals(existing.Bank, binding.Bank, StringComparison.Ordinal)) return;
        existing.Bank = null;
        existing.CandidateCount = Math.Max(existing.CandidateCount, binding.CandidateCount);
        existing.Note = "multiple area records do not prove one bank";
    }

    public Binding BindingFor(string modelName)
    {
        if (String.IsNullOrWhiteSpace(modelName)) return null;
        Binding value;
        return byModel.TryGetValue(modelName.Trim(), out value) ? value : null;
    }

    /// <summary>Returns the proved area; conflicting record and member evidence returns null.</summary>
    public string AreaFor(string modelName)
    {
        if (String.IsNullOrWhiteSpace(modelName)) return null;
        string name = modelName.Trim();
        Binding binding;
        byModel.TryGetValue(name, out binding);
        string recordArea = binding == null ? null : binding.Area;
        string memberArea;
        memberAreas.TryGetValue(name, out memberArea);
        bool shared = sharedMembers.Contains(name);
        if (recordArea != null)
        {
            if (!shared && memberArea != null && !String.Equals(recordArea, memberArea, StringComparison.OrdinalIgnoreCase)) return null;
            return recordArea;
        }
        return shared ? null : memberArea;
    }

    /// <summary>Returns stored banks in archive order, which is the order the game loads them.</summary>
    public IReadOnlyList<Bank> LoadOrderFor(string modelName)
    {
        string area = AreaFor(modelName);
        List<Bank> banks;
        return area != null && banksByArea.TryGetValue(area, out banks) ? banks.AsReadOnly() : Array.Empty<Bank>();
    }

    public byte[] ReadBankBytes(Bank bank, CancellationToken token)
    {
        if (bank == null) return null;
        string key = bank.ArchivePath + "|" + bank.MemberName;
        byte[] cached;
        if (bankByteCache.TryGetValue(key, out cached)) return cached;
        DqixAreaArchiveReader.Archive archive = DqixAreaArchiveReader.ReadArchive(bank.ArchivePath, token);
        DqixAreaArchiveReader.Member member;
        if (!archive.Members.TryGetValue(bank.MemberName, out member)) return null;
        bankByteCache[key] = member.Data;
        return member.Data;
    }
}
