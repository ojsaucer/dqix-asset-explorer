using System;
using System.Collections.Generic;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

/// <summary>
/// Read-only, source-bound texture facts for model inspection. It opens only verified members under
/// UNPACKED, uses exact raw Nitro names, and never consults thumbnail or preview caches.
/// </summary>
public sealed class DqixTextureInspector
{
    sealed class Hop
    {
        public string Container, Member;
        public int Index, Offset, Length;
    }
    sealed class Package
    {
        public string RelativePath, FullPath;
        public byte[] Bytes;
        public DqixGpcVerifier.Archive Gpc;
    }
    sealed class ModelSnapshot
    {
        public DqixTextureInspectorModelRef Reference;
        public Package Package;
        public byte[] ModelBytes;
        public string ChainText;
        public readonly List<Hop> Hops = new List<Hop>();
        public DqixNsbmdModel Model;
        public DqixTextureEvidence.Resource OwnTextures;
        public List<DqixTextureEvidence.StaticMaterialBinding> StaticBindings;
        public bool HasOwnTex0;
    }
    sealed class BoundRecord
    {
        public DqixTextureInspectorBinding Public;
        public DqixTextureEvidence.Texture Texture;
        public DqixTextureEvidence.Palette Palette;
        public DqixTextureEvidence.Resource Resource;
        public DqixTextureInspectorSourceLocation TextureSource, PaletteSource;
    }
    sealed class BankCandidate
    {
        public DqixGpcVerifier.Member Member;
        public byte[] Bytes;
        public DqixTextureEvidence.Resource Resource;
        public DqixTextureEvidence.Texture Texture;
        public DqixTextureEvidence.Palette Palette;
    }

    readonly string workspace;
    readonly string unpacked;
    readonly Dictionary<string, Package> packages = new Dictionary<string, Package>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, ModelSnapshot> models = new Dictionary<string, ModelSnapshot>(StringComparer.Ordinal);

    public DqixTextureInspector(string preparedWorkspace)
    {
        if (String.IsNullOrWhiteSpace(preparedWorkspace)) throw new ArgumentException("Prepared workspace is required.");
        workspace = Path.GetFullPath(preparedWorkspace).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        unpacked = Path.Combine(workspace, "UNPACKED");
        if (!Directory.Exists(unpacked)) throw new DirectoryNotFoundException("Prepared UNPACKED source tree is missing: " + unpacked);
    }

    /// <summary>Builds selected profiles and exact used-by links against a caller-supplied verified model inventory.</summary>
    public IList<DqixTextureInspectorResult> InspectMany(IEnumerable<DqixTextureInspectorModelRef> selectedModels,
        IEnumerable<DqixTextureInspectorModelRef> verifiedModelInventory)
    {
        if (selectedModels == null) throw new ArgumentNullException("selectedModels");
        if (verifiedModelInventory == null) throw new ArgumentNullException("verifiedModelInventory");
        var selected = selectedModels.ToArray();
        var inventory = verifiedModelInventory.Concat(selected).Where(m => m != null).ToArray();
        if (selected.Length == 0) return new List<DqixTextureInspectorResult>();
        foreach (var group in inventory.GroupBy(ModelKey, StringComparer.Ordinal))
        {
            if (models.ContainsKey(group.Key)) continue;
            ModelSnapshot snapshot = ReadModel(group.First());
            models.Add(group.Key, snapshot);
        }

        var bindingsBySource = new Dictionary<string, List<BoundRecord>>(StringComparer.Ordinal);
        var usedBy = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);
        foreach (var group in inventory.GroupBy(ModelKey, StringComparer.Ordinal))
        {
            ModelSnapshot snapshot = models[group.Key];
            List<BoundRecord> records = ResolveBindings(snapshot, group.First().ModelId);
            bindingsBySource[group.Key] = records;
            foreach (var reference in group)
                foreach (BoundRecord record in records)
                    if (record.Texture != null)
                    {
                        SortedSet<string> list;
                        if (!usedBy.TryGetValue(record.Public.TextureIdentity, out list))
                            usedBy[record.Public.TextureIdentity] = list = new SortedSet<string>(StringComparer.Ordinal);
                        list.Add(reference.ModelId);
                    }
        }

        var output = new List<DqixTextureInspectorResult>();
        foreach (DqixTextureInspectorModelRef reference in selected)
        {
            string key = ModelKey(reference);
            ModelSnapshot snapshot = models[key];
            List<BoundRecord> records = ResolveBindings(snapshot, reference.ModelId);
            var result = Project(snapshot, records, usedBy);
            output.Add(result);
        }
        return output;
    }

    public DqixTextureInspectorResult Inspect(DqixTextureInspectorModelRef selectedModel,
        IEnumerable<DqixTextureInspectorModelRef> verifiedModelInventory)
    {
        if (selectedModel == null) throw new ArgumentNullException("selectedModel");
        return InspectMany(new[] { selectedModel }, verifiedModelInventory).Single();
    }

    static string ModelKey(DqixTextureInspectorModelRef reference)
    {
        if (reference == null || String.IsNullOrWhiteSpace(reference.ModelId) ||
            String.IsNullOrWhiteSpace(reference.ArchiveRelativePath) || reference.MemberChain.Count == 0)
            throw new InvalidDataException("Incomplete verified model source reference.");
        return reference.ArchiveRelativePath.Replace('\\', '/') + "!" + reference.MemberPath;
    }

    Package ReadPackage(string relativePath)
    {
        Package existing;
        if (packages.TryGetValue(relativePath, out existing)) return existing;
        string normalized = relativePath.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
        string full = Path.GetFullPath(Path.Combine(unpacked, normalized));
        if (!full.StartsWith(unpacked + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Texture inspector package escaped UNPACKED.");
        for (string path = full; !String.IsNullOrEmpty(path); path = Path.GetDirectoryName(path))
        {
            if (File.Exists(path) || Directory.Exists(path))
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("Texture inspector refuses linked source paths.");
            if (String.Equals(path, unpacked, StringComparison.OrdinalIgnoreCase)) break;
        }
        var info = new FileInfo(full);
        if (!info.Exists || info.Length < 20 || info.Length > 128L * 1024L * 1024L)
            throw new InvalidDataException("Model package is absent or outside the bounded size.");
        byte[] bytes = File.ReadAllBytes(full);
        DqixGpcVerifier.Archive gpc = DqixGpcVerifier.Read(bytes);
        var package = new Package { RelativePath = "UNPACKED/" + relativePath.Replace('\\', '/'), FullPath = full, Bytes = bytes, Gpc = gpc };
        packages.Add(relativePath, package);
        return package;
    }

    ModelSnapshot ReadModel(DqixTextureInspectorModelRef reference)
    {
        Package package = ReadPackage(reference.ArchiveRelativePath);
        byte[] current = package.Bytes;
        var hops = new List<Hop>();
        var memberNames = new List<string>();
        for (int i = 0; i < reference.MemberChain.Count; i++)
        {
            string memberName = reference.MemberChain[i];
            if (current.Length > 0 && current[0] == 0x10) current = DqixAssetContainers.DecodeLz10(current);
            string signature = current.Length >= 4 ? Encoding.ASCII.GetString(current, 0, 4) : "";
            if (signature == "GPC1" || signature == "GPC2")
            {
                DqixGpcVerifier.Member[] matches = (i == 0 ? package.Gpc : DqixGpcVerifier.Read(current)).Members
                    .Where(member => String.Equals(member.Name, memberName, StringComparison.Ordinal)).ToArray();
                if (matches.Length != 1) throw new InvalidDataException("Exact GPC member " + memberName + " resolved " + matches.Length + " times.");
                DqixGpcVerifier.Member gpcMember = matches[0];
                hops.Add(new Hop { Container = memberNames.Count == 0 ? package.RelativePath : String.Join("!", memberNames),
                    Member = gpcMember.Name, Index = gpcMember.Index, Offset = gpcMember.Offset, Length = gpcMember.StoredLength });
                current = gpcMember.Data;
            }
            else if (signature == "NARC")
            {
                NarcFile narc = NarcReader.Read(current);
                if (!String.IsNullOrEmpty(narc.Error)) throw new InvalidDataException("Nested NARC refused: " + narc.Error);
                NarcMember[] matches = narc.Members.Where(member => String.Equals(member.Name, memberName, StringComparison.Ordinal)).ToArray();
                if (matches.Length != 1) throw new InvalidDataException("Exact NARC member " + memberName + " resolved " + matches.Length + " times.");
                NarcMember narcMember = matches[0];
                hops.Add(new Hop { Container = memberNames.Count == 0 ? package.RelativePath : String.Join("!", memberNames),
                    Member = narcMember.Name, Index = narc.Members.IndexOf(narcMember), Offset = narcMember.Offset, Length = narcMember.Length });
                current = narcMember.Data;
            }
            else throw new InvalidDataException("Unsupported exact member container " + signature + " before " + memberName + ".");
            memberNames.Add(memberName);
        }
        if (current.Length > 0 && current[0] == 0x10) current = DqixAssetContainers.DecodeLz10(current);
        if (current.Length < 16 || Encoding.ASCII.GetString(current, 0, 4) != "BMD0")
            throw new InvalidDataException("Verified model member chain did not end at a BMD0.");
        var model = DqixNsbmd.ReadGeometry(current, reference.MemberPath);
        List<DqixTextureEvidence.StaticMaterialBinding> staticBindings = DqixTextureEvidence.ReadStaticMaterialBindings(current);
        if (staticBindings.Count == 0) throw new InvalidDataException("No static material bindings were decoded from the model.");
        int firstBlock = staticBindings[0].BlockOffset;
        staticBindings = staticBindings.Where(binding => binding.BlockOffset == firstBlock && binding.ModelIndex == 0).ToList();
        if (staticBindings.Count != model.Materials.Count)
            throw new InvalidDataException("Native material dictionary count disagrees with the exact static binding table.");
        var own = DqixTextureEvidence.ReadRawNamesForInspection(current);
        bool hasTex0 = HasTex0(current);
        var snapshot = new ModelSnapshot { Reference = reference, Package = package, ModelBytes = current, Model = model,
            StaticBindings = staticBindings, OwnTextures = own, HasOwnTex0 = hasTex0,
            ChainText = String.Join("!", memberNames) };
        snapshot.Hops.AddRange(hops);
        return snapshot;
    }

    static bool HasTex0(byte[] bytes)
    {
        if (bytes == null || bytes.Length < 16) return false;
        int header = bytes[12] | bytes[13] << 8, sections = bytes[14] | bytes[15] << 8;
        if (sections < 1 || sections > 8 || header < 16 || header > bytes.Length - sections * 4) return false;
        for (int i = 0; i < sections; i++)
        {
            int at = header + i * 4;
            int offset = bytes[at] | bytes[at + 1] << 8 | bytes[at + 2] << 16 | bytes[at + 3] << 24;
            if (offset >= 0 && offset <= bytes.Length - 4 && Encoding.ASCII.GetString(bytes, offset, 4) == "TEX0") return true;
        }
        return false;
    }

    List<BoundRecord> ResolveBindings(ModelSnapshot snapshot, string modelId)
    {
        var result = new List<BoundRecord>();
        foreach (DqixTextureEvidence.StaticMaterialBinding pair in snapshot.StaticBindings.OrderBy(item => item.MaterialIndex))
        {
            var record = new BoundRecord();
            DqixTextureInspectorBinding info = new DqixTextureInspectorBinding {
                ModelId = modelId, MaterialIndex = pair.MaterialIndex,
                MaterialName = DqixTextureEvidence.DisplayName(pair.MaterialNameBytes),
                MaterialNameBytesHex = Hex(pair.MaterialNameBytes),
                TextureName = pair.TextureNameBytes == null ? "" : DqixTextureEvidence.DisplayName(pair.TextureNameBytes),
                PaletteName = pair.PaletteNameBytes == null ? "" : DqixTextureEvidence.DisplayName(pair.PaletteNameBytes),
                State = "Unknown", Provenance = "exact NSBMD material dictionary", Reason = pair.Reason ?? "",
                MaterialNameSource = new DqixTextureInspectorSourceLocation { ArchivePath = snapshot.Package.RelativePath,
                    MemberPath = snapshot.Reference.MemberPath, MemberIdentity = snapshot.Package.RelativePath + "!" + snapshot.Reference.MemberPath,
                    OffsetDomain = "decoded NSBMD member", ByteOffset = pair.MaterialNameOffset, ByteLength = 16,
                    ContainerMemberOffset = snapshot.Hops[0].Offset, ContainerMemberIndex = snapshot.Hops[0].Index, ContainerChain = ChainDescribe(snapshot) } };
            record.Public = info;
            if (pair.TextureNameBytes == null || pair.TextureNameBytes.Length != 16)
            {
                if (String.IsNullOrEmpty(info.Reason)) info.Reason = "material has no exact texture dictionary reference";
                result.Add(record); continue;
            }

            DqixTextureEvidence.Texture[] ownTextures = snapshot.OwnTextures.Textures
                .Where(texture => DqixTextureEvidence.RawNameEquals(texture.NameBytes, pair.TextureNameBytes)).ToArray();
            if (ownTextures.Length > 1)
            {
                info.Reason = "model TEX0 contains duplicate exact texture names"; result.Add(record); continue;
            }
            if (ownTextures.Length == 1)
            {
                DqixTextureEvidence.Palette palette = null;
                if (pair.PaletteNameBytes != null)
                {
                    DqixTextureEvidence.Palette[] ownPalettes = snapshot.OwnTextures.Palettes
                        .Where(entry => DqixTextureEvidence.RawNameEquals(entry.NameBytes, pair.PaletteNameBytes)).ToArray();
                    if (ownPalettes.Length != 1)
                    { info.Reason = "exact model TEX0 palette count is " + ownPalettes.Length.ToString(CultureInfo.InvariantCulture); result.Add(record); continue; }
                    palette = ownPalettes[0];
                }
                else if (ownTextures[0].Format != 7)
                { info.Reason = "palette-free material is not the native direct-color format"; result.Add(record); continue; }
                SetBound(snapshot, record, ownTextures[0], palette, null, 1, "Verified model TEX0 exact raw-name binding", false);
                result.Add(record); continue;
            }

            if (snapshot.HasOwnTex0)
            { info.Reason = "model has TEX0 but no exact texture member for the material's raw name"; result.Add(record); continue; }
            if (pair.PaletteNameBytes == null)
            { info.Reason = "approved no-TEX0 bank rule requires exact texture and palette names"; result.Add(record); continue; }
            ResolveRuleChosenBank(snapshot, record, pair);
            result.Add(record);
        }
        return result;
    }

    void ResolveRuleChosenBank(ModelSnapshot snapshot, BoundRecord record, DqixTextureEvidence.StaticMaterialBinding pair)
    {
        var exact = new List<BankCandidate>();
        foreach (DqixGpcVerifier.Member member in snapshot.Package.Gpc.Members.Where(entry => entry.Name.EndsWith(".nsbtx", StringComparison.OrdinalIgnoreCase)))
        {
            byte[] bankBytes = member.Data;
            if (bankBytes.Length > 0 && bankBytes[0] == 0x10)
            {
                try { bankBytes = DqixAssetContainers.DecodeLz10(bankBytes); }
                catch (InvalidDataException) { continue; }
            }
            DqixTextureEvidence.Resource resource;
            try { resource = DqixTextureEvidence.ReadRawNamesForInspection(bankBytes); }
            catch (InvalidDataException) { continue; }
            DqixTextureEvidence.Texture[] textures = resource.Textures.Where(t => DqixTextureEvidence.RawNameEquals(t.NameBytes, pair.TextureNameBytes)).ToArray();
            DqixTextureEvidence.Palette[] palettes = resource.Palettes.Where(p => DqixTextureEvidence.RawNameEquals(p.NameBytes, pair.PaletteNameBytes)).ToArray();
            if (textures.Length == 1 && palettes.Length == 1)
                exact.Add(new BankCandidate { Member = member, Bytes = bankBytes, Resource = resource, Texture = textures[0], Palette = palettes[0] });
        }
        record.Public.CandidateCount = exact.Count;
        string textureName = DqixTextureEvidence.DisplayName(pair.TextureNameBytes);
        int underscore = textureName.LastIndexOf('_');
        string textureStem = underscore > 0 && underscore < textureName.Length - 1 ? textureName.Substring(0, underscore) : textureName;
        BankCandidate[] stemMatches = exact.Where(candidate =>
            String.Equals(Path.GetFileNameWithoutExtension(candidate.Member.Name), textureStem, StringComparison.Ordinal)).ToArray();
        if (stemMatches.Length != 1)
        {
            record.Public.Reason = "approved same-GP2 rule found " + exact.Count.ToString(CultureInfo.InvariantCulture) +
                " exact texture/palette candidates and " + stemMatches.Length.ToString(CultureInfo.InvariantCulture) + " unique stem matches";
            record.Public.Provenance = "unbound; no bank chosen";
            return;
        }
        BankCandidate chosen = stemMatches[0];
        string chosenIdentity = snapshot.Package.RelativePath + "!" + chosen.Member.Name + "[index=" +
            chosen.Member.Index.ToString(CultureInfo.InvariantCulture) + ";sha256=" + chosen.Member.SHA256 + "]";
        SetBound(snapshot, record, chosen.Texture, chosen.Palette, chosen, exact.Count,
            "rule-chosen same-container GP2 bank", true);
        record.Public.ChosenBankIdentity = chosenIdentity;
    }

    void SetBound(ModelSnapshot snapshot, BoundRecord record, DqixTextureEvidence.Texture texture,
        DqixTextureEvidence.Palette palette, BankCandidate bank, int candidateCount, string provenance, bool ruleChosen)
    {
        DqixTextureInspectorBinding info = record.Public;
        info.State = "Verified";
        info.Provenance = provenance;
        info.CandidateCount = candidateCount;
        info.Reason = "";
        info.TextureIdentity = TextureIdentity(snapshot, texture, bank);
        info.TextureSource = TextureLocation(snapshot, texture, bank);
        record.Texture = texture; record.TextureSource = info.TextureSource;
        record.Resource = bank == null ? snapshot.OwnTextures : bank.Resource;
        if (palette != null)
        {
            info.PaletteIdentity = PaletteIdentity(snapshot, palette, bank);
            info.PaletteSource = PaletteLocation(snapshot, palette, bank);
            record.Palette = palette; record.PaletteSource = info.PaletteSource;
        }
        if (ruleChosen)
        {
            info.ChosenBankIdentity = snapshot.Package.RelativePath + "!" + bank.Member.Name + "[index=" +
                bank.Member.Index.ToString(CultureInfo.InvariantCulture) + ";sha256=" + bank.Member.SHA256 + "]";
        }
    }

    static string TextureIdentity(ModelSnapshot snapshot, DqixTextureEvidence.Texture texture, BankCandidate bank)
    {
        string member = bank == null ? snapshot.Reference.MemberPath : bank.Member.Name;
        string root = snapshot.Package.RelativePath + "!" + member;
        return root + "#TEX0:" + texture.BlockOffset.ToString(CultureInfo.InvariantCulture) + ":texture:" +
            texture.EntryIndex.ToString(CultureInfo.InvariantCulture) + "@" + texture.DataOffset.ToString(CultureInfo.InvariantCulture);
    }
    static string PaletteIdentity(ModelSnapshot snapshot, DqixTextureEvidence.Palette palette, BankCandidate bank)
    {
        string member = bank == null ? snapshot.Reference.MemberPath : bank.Member.Name;
        return snapshot.Package.RelativePath + "!" + member + "#TEX0:" + palette.BlockOffset.ToString(CultureInfo.InvariantCulture) +
            ":palette:" + palette.EntryIndex.ToString(CultureInfo.InvariantCulture) + "@" + palette.DataOffset.ToString(CultureInfo.InvariantCulture);
    }
    static DqixTextureInspectorSourceLocation TextureLocation(ModelSnapshot snapshot, DqixTextureEvidence.Texture texture, BankCandidate bank)
    {
        string member = bank == null ? snapshot.Reference.MemberPath : bank.Member.Name;
        int outerIndex = bank == null ? snapshot.Hops[0].Index : bank.Member.Index;
        int outerOffset = bank == null ? snapshot.Hops[0].Offset : bank.Member.Offset;
        return new DqixTextureInspectorSourceLocation {
            ArchivePath = snapshot.Package.RelativePath,
            MemberPath = member,
            MemberIdentity = bank == null ? snapshot.Package.RelativePath + "!" + member : snapshot.Package.RelativePath + "!" + bank.Member.Name + "[index=" + bank.Member.Index + "]",
            OffsetDomain = bank == null ? "decoded NSBMD member" : "decoded NSBTX member",
            ByteOffset = texture.DataOffset, ByteLength = texture.Data.Length,
            ExtraByteOffset = texture.ExtraOffset, ExtraByteLength = texture.Extra == null ? 0 : texture.Extra.Length,
            ContainerMemberOffset = outerOffset,
            ContainerMemberIndex = outerIndex,
            ContainerChain = bank == null ? ChainDescribe(snapshot) : snapshot.Package.RelativePath + "!" + bank.Member.Name + "[index=" + bank.Member.Index + ";offset=" + bank.Member.Offset + "]"
        };
    }
    static DqixTextureInspectorSourceLocation PaletteLocation(ModelSnapshot snapshot, DqixTextureEvidence.Palette palette, BankCandidate bank)
    {
        string member = bank == null ? snapshot.Reference.MemberPath : bank.Member.Name;
        int outerIndex = bank == null ? snapshot.Hops[0].Index : bank.Member.Index;
        int outerOffset = bank == null ? snapshot.Hops[0].Offset : bank.Member.Offset;
        int length = PaletteByteLength(palette, bank == null ? snapshot.OwnTextures : bank.Resource);
        return new DqixTextureInspectorSourceLocation {
            ArchivePath = snapshot.Package.RelativePath, MemberPath = member,
            MemberIdentity = bank == null ? snapshot.Package.RelativePath + "!" + member : snapshot.Package.RelativePath + "!" + bank.Member.Name + "[index=" + bank.Member.Index + "]",
            OffsetDomain = bank == null ? "decoded NSBMD member" : "decoded NSBTX member",
            ByteOffset = palette.DataOffset, ByteLength = length,
            ContainerMemberOffset = outerOffset,
            ContainerMemberIndex = outerIndex,
            ContainerChain = bank == null ? ChainDescribe(snapshot) : snapshot.Package.RelativePath + "!" + bank.Member.Name + "[index=" + bank.Member.Index + ";offset=" + bank.Member.Offset + "]"
        };
    }
    static int PaletteByteLength(DqixTextureEvidence.Palette palette, DqixTextureEvidence.Resource resource)
    {
        int end = palette.Data.Length;
        foreach (DqixTextureEvidence.Palette other in resource.Palettes)
            if (other.BlockOffset == palette.BlockOffset && other.Offset > palette.Offset && other.Offset < end) end = other.Offset;
        return Math.Max(0, end - palette.Offset);
    }
    static int PaletteEntryCount(DqixTextureEvidence.Palette palette, DqixTextureEvidence.Resource resource)
    {
        int bytes = PaletteByteLength(palette, resource);
        if ((bytes & 1) != 0) throw new InvalidDataException("Nitro palette byte range is not a whole number of 16-bit entries.");
        return bytes / 2;
    }
    static uint[] PaletteRgbaEntries(DqixTextureEvidence.Palette palette, int count)
    {
        var entries = new uint[count];
        for (int i = 0; i < count; i++)
        {
            int offset = checked(palette.Offset + i * 2);
            if (palette.Data == null || offset < 0 || offset > palette.Data.Length - 2)
                throw new InvalidDataException("Verified palette entry is outside its stored byte range.");
            int rgb = palette.Data[offset] | palette.Data[offset + 1] << 8;
            int r5 = rgb & 31, g5 = (rgb >> 5) & 31, b5 = (rgb >> 10) & 31;
            uint r = (uint)((r5 << 3) | (r5 >> 2));
            uint g = (uint)((g5 << 3) | (g5 >> 2));
            uint b = (uint)((b5 << 3) | (b5 >> 2));
            entries[i] = (r << 24) | (g << 16) | (b << 8) | 255u;
        }
        return entries;
    }
    static string ChainDescribe(ModelSnapshot snapshot)
    {
        return String.Join(" -> ", snapshot.Hops.Select(hop => hop.Member + "[index=" + hop.Index.ToString(CultureInfo.InvariantCulture) +
            ";offset=" + hop.Offset.ToString(CultureInfo.InvariantCulture) + ";length=" + hop.Length.ToString(CultureInfo.InvariantCulture) + "]"));
    }

    DqixTextureInspectorResult Project(ModelSnapshot snapshot, List<BoundRecord> bindings,
        Dictionary<string, SortedSet<string>> usedBy)
    {
        var result = new DqixTextureInspectorResult { ModelId = snapshot.Reference.ModelId,
            PartCount = snapshot.Model.Shapes.Count, TriangleCount = snapshot.Model.TriangleCount, MaterialBindingCount = bindings.Count };
        var textures = new Dictionary<string, DqixTextureInspectorTexture>(StringComparer.Ordinal);
        var palettes = new Dictionary<string, DqixTextureInspectorPalette>(StringComparer.Ordinal);
        foreach (BoundRecord bound in bindings)
        {
            result.Bindings.Add(bound.Public);
            if (bound.Texture == null) continue;
            DqixTextureInspectorTexture texture;
            if (!textures.TryGetValue(bound.Public.TextureIdentity, out texture))
            {
                string formatName; int bitDepth; string tiling;
                Format(bound.Texture.Format, out formatName, out bitDepth, out tiling);
                texture = new DqixTextureInspectorTexture {
                    Identity = bound.Public.TextureIdentity, Name = DqixTextureEvidence.DisplayName(bound.Texture.NameBytes),
                    Width = bound.Texture.Width, Height = bound.Texture.Height, FormatCode = bound.Texture.Format,
                    FormatName = formatName, BitDepth = bitDepth, StoredTiling = tiling, Source = bound.TextureSource,
                    NativeName = bound.Texture.Name ?? "", NativeNameBytes = bound.Texture.NameBytes ?? new byte[0],
                    NativeData = bound.Texture.Data ?? new byte[0], NativeExtra = bound.Texture.Extra ?? new byte[0],
                    NativeOriginalWidth = bound.Texture.OriginalWidth, NativeOriginalHeight = bound.Texture.OriginalHeight,
                    NativeParameters = bound.Texture.Params
                };
                SortedSet<string> modelsUsing;
                if (usedBy.TryGetValue(texture.Identity, out modelsUsing)) texture.UsedByModelIds.AddRange(modelsUsing);
                textures.Add(texture.Identity, texture);
            }
            if (bound.Palette != null)
            {
                DqixTextureInspectorPalette palette;
                if (!palettes.TryGetValue(bound.Public.PaletteIdentity, out palette))
                {
                    palette = new DqixTextureInspectorPalette {
                        Identity = bound.Public.PaletteIdentity, Name = DqixTextureEvidence.DisplayName(bound.Palette.NameBytes),
                        EntryCount = PaletteEntryCount(bound.Palette, bound.Resource ?? snapshot.OwnTextures),
                        RgbaEntries = PaletteRgbaEntries(bound.Palette, PaletteEntryCount(bound.Palette, bound.Resource ?? snapshot.OwnTextures)),
                        Source = bound.PaletteSource, NativeName = bound.Palette.Name ?? "",
                        NativeNameBytes = bound.Palette.NameBytes ?? new byte[0], NativeData = bound.Palette.Data ?? new byte[0],
                        NativeOffset = bound.Palette.Offset
                    };
                    palettes.Add(palette.Identity, palette);
                    result.Palettes.Add(palette);
                }
                if (!texture.Palettes.Any(existing => String.Equals(existing.Identity, palette.Identity, StringComparison.Ordinal))) texture.Palettes.Add(palette);
                result.Relationships.Add(new DqixTextureInspectorRelationship { From = texture.Identity, Type = "texture-to-palette", To = palette.Identity,
                    Evidence = "exact raw palette name in the same verified TEX0/BTX0 member" });
            }
            result.Relationships.Add(new DqixTextureInspectorRelationship { From = "model:" + result.ModelId,
                Type = "material-to-texture", To = texture.Identity,
                Evidence = "material index " + bound.Public.MaterialIndex.ToString(CultureInfo.InvariantCulture) + "; " + bound.Public.Provenance });
            foreach (string modelId in texture.UsedByModelIds)
                result.Relationships.Add(new DqixTextureInspectorRelationship { From = texture.Identity, Type = "texture-used-by-model",
                    To = "model:" + modelId, Evidence = "same exact archive/member/TEX0 entry identity" });
        }
        result.Textures.AddRange(textures.Values.OrderBy(texture => texture.Identity, StringComparer.Ordinal));
        result.UniqueTextureMemberCount = textures.Count;
        result.UniquePaletteCount = palettes.Count;
        AddUvTriangles(snapshot, bindings, textures, result);
        return result;
    }

    static void AddUvTriangles(ModelSnapshot snapshot, List<BoundRecord> bindings,
        Dictionary<string, DqixTextureInspectorTexture> textures, DqixTextureInspectorResult result)
    {
        var boundByMaterial = bindings.ToDictionary(record => record.Public.MaterialIndex);
        foreach (DqixNsbmdDraw draw in snapshot.Model.RenderDraws)
        {
            DqixNsbmdShape shape = snapshot.Model.Shapes.FirstOrDefault(item => item.Index == draw.ShapeIndex);
            BoundRecord binding;
            if (shape == null || !draw.Visible || !boundByMaterial.TryGetValue(draw.MaterialIndex, out binding) ||
                binding.Texture == null || !textures.ContainsKey(binding.Public.TextureIdentity)) continue;
            int triangles = shape.Triangles.Count / 3;
            for (int triangle = 0; triangle < triangles; triangle++)
            {
                int a = shape.Triangles[triangle * 3], b = shape.Triangles[triangle * 3 + 1], c = shape.Triangles[triangle * 3 + 2];
                if (a < 0 || b < 0 || c < 0 || a >= shape.Texcoords.Count || b >= shape.Texcoords.Count || c >= shape.Texcoords.Count ||
                    a >= shape.TexcoordPresent.Count || b >= shape.TexcoordPresent.Count || c >= shape.TexcoordPresent.Count ||
                    !shape.TexcoordPresent[a] || !shape.TexcoordPresent[b] || !shape.TexcoordPresent[c]) continue;
                float[][] uv = new[] { shape.Texcoords[a], shape.Texcoords[b], shape.Texcoords[c] };
                if (uv.Any(point => point == null || point.Length < 2 || Single.IsNaN(point[0]) || Single.IsInfinity(point[0]) || Single.IsNaN(point[1]) || Single.IsInfinity(point[1]))) continue;
                result.UvTriangles.Add(new DqixTextureInspectorUvTriangle {
                    ModelId = snapshot.Reference.ModelId, TextureIdentity = binding.Public.TextureIdentity,
                    PartIndex = shape.Index, DrawOrdinal = draw.Ordinal, TriangleIndex = triangle,
                    MinU = uv.Min(point => (double)point[0]), MaxU = uv.Max(point => (double)point[0]),
                    MinV = uv.Min(point => (double)point[1]), MaxV = uv.Max(point => (double)point[1])
                });
            }
        }
    }

    public static void ExportPng(DqixTextureInspectorTexture texture, DqixTextureInspectorPalette palette, string outputPath)
    {
        if (texture == null || texture.NativeData == null || String.IsNullOrWhiteSpace(outputPath)) throw new ArgumentException("A verified texture and output path are required.");
        if (palette != null && !texture.Palettes.Any(candidate => String.Equals(candidate.Identity, palette.Identity, StringComparison.Ordinal)))
            throw new InvalidDataException("Palette is not an exact material-proved palette relationship for this texture member.");
        string full = Path.GetFullPath(outputPath);
        using (var bitmap = DqixTextureEvidence.Decode(ToNativeTexture(texture), ToNativePalette(palette)))
            bitmap.Save(full, ImageFormat.Png);
    }

    public static string DecodedRgbaSHA256(DqixTextureInspectorTexture texture, DqixTextureInspectorPalette palette)
    {
        if (texture == null || texture.NativeData == null) throw new ArgumentException("A verified texture is required.");
        if (palette != null && !texture.Palettes.Any(candidate => String.Equals(candidate.Identity, palette.Identity, StringComparison.Ordinal)))
            throw new InvalidDataException("Palette is not an exact material-proved palette relationship for this texture member.");
        using (var bitmap = DqixTextureEvidence.Decode(ToNativeTexture(texture), ToNativePalette(palette)))
            return DqixTextureExport.NativeRgbaHash(bitmap);
    }

    /// <summary>Returns exact decoded pixels packed as 0xRRGGBBAA for a verified texture and palette binding.</summary>
    public static uint[] DecodedRgbaPixels(DqixTextureInspectorTexture texture, DqixTextureInspectorPalette palette)
    {
        if (texture == null || texture.NativeData == null) throw new ArgumentException("A verified texture is required.");
        if (palette != null && !texture.Palettes.Any(candidate => String.Equals(candidate.Identity, palette.Identity, StringComparison.Ordinal)))
            throw new InvalidDataException("Palette is not an exact material-proved palette relationship for this texture member.");
        using (var bitmap = DqixTextureEvidence.Decode(ToNativeTexture(texture), ToNativePalette(palette)))
        {
            var pixels = new uint[checked(bitmap.Width * bitmap.Height)];
            for (int y = 0; y < bitmap.Height; y++)
            for (int x = 0; x < bitmap.Width; x++)
            {
                var color = bitmap.GetPixel(x, y);
                pixels[y * bitmap.Width + x] = ((uint)color.R << 24) | ((uint)color.G << 16) | ((uint)color.B << 8) | color.A;
            }
            return pixels;
        }
    }

    /// <summary>Returns the source palette slot for an indexed texel, or null for direct-colour formats.</summary>
    public static int? PaletteIndexAt(DqixTextureInspectorTexture texture, int x, int y)
    {
        if (texture == null || texture.NativeData == null) return null;
        var native = ToNativeTexture(texture);
        if (x < 0 || y < 0 || x >= native.Width || y >= native.Height || native.Data == null) return null;
        int pixel = checked(y * native.Width + x);
        switch (native.Format)
        {
            case 1: return (uint)pixel < (uint)native.Data.Length ? native.Data[pixel] & 31 : (int?)null;
            case 2: return (uint)(pixel / 4) < (uint)native.Data.Length ? (native.Data[pixel / 4] >> ((pixel & 3) * 2)) & 3 : (int?)null;
            case 3: return (uint)(pixel / 2) < (uint)native.Data.Length ? (native.Data[pixel / 2] >> ((pixel & 1) * 4)) & 15 : (int?)null;
            case 4: return (uint)pixel < (uint)native.Data.Length ? native.Data[pixel] : (int?)null;
            case 5:
                if (native.Extra == null || native.Width % 4 != 0 || native.Height % 4 != 0) return null;
                int block = (y / 4) * (native.Width / 4) + x / 4;
                int blockOffset = checked(block * 2);
                int texelOffset = checked(block * 4);
                if (blockOffset > native.Extra.Length - 2 || texelOffset > native.Data.Length - 4) return null;
                int bits = 2 * (4 * (y & 3) + (x & 3));
                int texel = (int)((((uint)native.Data[texelOffset] | (uint)native.Data[texelOffset + 1] << 8
                    | (uint)native.Data[texelOffset + 2] << 16 | (uint)native.Data[texelOffset + 3] << 24) >> bits) & 3);
                int extra = native.Extra[blockOffset] | native.Extra[blockOffset + 1] << 8;
                return (extra & 16383) * 2 + texel;
            case 6: return (uint)pixel < (uint)native.Data.Length ? native.Data[pixel] & 7 : (int?)null;
            default: return null;
        }
    }

    /// <summary>Reads the original encoded segment at the reported member-relative offset, for byte proofs.</summary>
    public static byte[] ReadSourceSegment(string preparedWorkspace, DqixTextureInspectorSourceLocation source, bool extraSegment)
    {
        if (source == null) throw new ArgumentNullException("source");
        string root = Path.GetFullPath(preparedWorkspace).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string unpackedRoot = Path.Combine(root, "UNPACKED");
        string archive = source.ArchivePath.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
        if (!archive.StartsWith("UNPACKED" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Texture source does not point into UNPACKED.");
        string full = Path.GetFullPath(Path.Combine(root, archive));
        if (!full.StartsWith(unpackedRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Texture source path escaped UNPACKED.");
        byte[] current = File.ReadAllBytes(full);
        string[] members = (source.MemberPath ?? "").Split(new[] { '!' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (string name in members)
        {
            if (current.Length > 0 && current[0] == 0x10) current = DqixAssetContainers.DecodeLz10(current);
            string signature = current.Length >= 4 ? Encoding.ASCII.GetString(current, 0, 4) : "";
            if (signature == "GPC1" || signature == "GPC2")
            {
                DqixGpcVerifier.Member[] matches = DqixGpcVerifier.Read(current).Members.Where(member =>
                    String.Equals(member.Name, name, StringComparison.Ordinal)).ToArray();
                if (matches.Length != 1) throw new InvalidDataException("Source member resolved " + matches.Length + " times: " + name);
                current = matches[0].Data;
            }
            else if (signature == "NARC")
            {
                NarcFile narc = NarcReader.Read(current);
                if (!String.IsNullOrEmpty(narc.Error)) throw new InvalidDataException("Nested NARC refused: " + narc.Error);
                NarcMember[] matches = narc.Members.Where(member => String.Equals(member.Name, name, StringComparison.Ordinal)).ToArray();
                if (matches.Length != 1) throw new InvalidDataException("Source member resolved " + matches.Length + " times: " + name);
                current = matches[0].Data;
            }
            else throw new InvalidDataException("Unsupported source container " + signature + " before " + name);
        }
        if (current.Length > 0 && current[0] == 0x10) current = DqixAssetContainers.DecodeLz10(current);
        long offset = extraSegment ? source.ExtraByteOffset : source.ByteOffset;
        int length = extraSegment ? source.ExtraByteLength : source.ByteLength;
        if (offset < 0 || length < 0 || offset > current.LongLength - length)
            throw new InvalidDataException("Texture source byte range is outside the decoded member.");
        byte[] result = new byte[length]; Buffer.BlockCopy(current, checked((int)offset), result, 0, length); return result;
    }

    public static DqixTextureInspectorStoredExport ExportStoredBytes(DqixTextureInspectorTexture texture, string outputStem)
    {
        if (texture == null || texture.NativeData == null || String.IsNullOrWhiteSpace(outputStem)) throw new ArgumentException("A verified texture and output stem are required.");
        string stem = Path.GetFullPath(outputStem);
        string dataPath = stem + ".texel-data.bin";
        string extraPath = stem + ".texel-extra.bin";
        if (File.Exists(dataPath) || File.Exists(extraPath)) throw new IOException("Texture inspector export destination already exists.");
        File.WriteAllBytes(dataPath, texture.NativeData);
        File.WriteAllBytes(extraPath, texture.NativeExtra ?? new byte[0]);
        return new DqixTextureInspectorStoredExport { TexelDataPath = dataPath, ExtraDataPath = extraPath,
            TexelDataSHA256 = Hash(texture.NativeData), ExtraDataSHA256 = Hash(texture.NativeExtra ?? new byte[0]) };
    }

    static DqixTextureEvidence.Texture ToNativeTexture(DqixTextureInspectorTexture value)
    {
        return new DqixTextureEvidence.Texture { Name = value.NativeName, NameBytes = value.NativeNameBytes,
            Width = value.Width, Height = value.Height, Format = value.FormatCode,
            OriginalWidth = value.NativeOriginalWidth, OriginalHeight = value.NativeOriginalHeight,
            Params = value.NativeParameters, Data = value.NativeData, Extra = value.NativeExtra };
    }

    static DqixTextureEvidence.Palette ToNativePalette(DqixTextureInspectorPalette value)
    {
        return value == null ? null : new DqixTextureEvidence.Palette { Name = value.NativeName,
            NameBytes = value.NativeNameBytes, Data = value.NativeData, Offset = value.NativeOffset };
    }

    static void Format(int code, out string name, out int bits, out string tiling)
    {
        switch (code)
        {
            case 1: name = "A3I5 indexed with 3-bit alpha"; bits = 8; tiling = "8x8 texel tiles"; return;
            case 2: name = "2-bit indexed"; bits = 2; tiling = "8x8 texel tiles"; return;
            case 3: name = "4-bit indexed"; bits = 4; tiling = "8x8 texel tiles"; return;
            case 4: name = "8-bit indexed"; bits = 8; tiling = "8x8 texel tiles"; return;
            case 5: name = "4x4 compressed texture"; bits = 2; tiling = "4x4 compressed blocks"; return;
            case 6: name = "A5I3 indexed with 5-bit alpha"; bits = 8; tiling = "8x8 texel tiles"; return;
            case 7: name = "direct RGB555 with 1-bit alpha"; bits = 16; tiling = "8x8 texel tiles"; return;
            default: throw new InvalidDataException("Unsupported native texture format code " + code.ToString(CultureInfo.InvariantCulture) + ".");
        }
    }
    static string Hash(byte[] bytes)
    {
        using (SHA256 sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
    }
    static string Hex(byte[] bytes)
    {
        return bytes == null ? "" : BitConverter.ToString(bytes).Replace("-", "");
    }
}
