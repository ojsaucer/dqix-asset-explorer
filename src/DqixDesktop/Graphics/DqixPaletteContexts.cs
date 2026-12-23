using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;

// Resolves an explicitly approved context, not the semantic meaning of a caller.
public static class DqixPaletteContexts
{
    public sealed class Member
    {
        public string Kind, Name, SHA256;
        public int Index, Offset, StoredLength, DecodedLength;
    }
    public sealed class Source
    {
        public string Id, SHA256;
        public Member[] Members;
    }
    public sealed class Evidence
    {
        public string Id, SourceId, SHA256;
    }
    public sealed class Consumer
    {
        public string Kind;
        public Source Source;
        public int Cell, Part, Offset, Mapping;
    }
    public sealed class Patch
    {
        public string Id, EvidenceId, RangeSHA256;
        public Source Source;
        public int Offset, Length, FirstColor;
    }
    public sealed class Binding
    {
        public string Id, Engine, Memory, IndexZero, Encoding, ContextBoundary;
        public string ConsumerEvidenceId, EngineEvidenceId, PatchEvidenceId;
        public Source Palette;
        public Consumer Consumer;
        public Evidence[] Evidence;
        public int StoredBankIndex, LogicalBank, HardwareBank, UploadBase, DestinationOffset;
        public int PaletteOffset, PaletteLength;
        public string PaletteRangeSHA256, EffectivePaletteSHA256, PatchContract;
        public string[] RequiredPatchIds;
        public Patch[] Patches;
    }
    public sealed class VerifiedPaletteContext
    {
        readonly ushort[] colors;
        readonly string id, engine, fingerprint, originalHash, effectiveHash, boundary;
        readonly int bank, logicalBank, destination;
        internal VerifiedPaletteContext(Binding b, string hash, ushort[] words)
        {
            id = b.Id; engine = b.Engine; fingerprint = hash; bank = b.HardwareBank;
            logicalBank = b.LogicalBank; destination = b.DestinationOffset;
            originalHash = b.PaletteRangeSHA256; effectiveHash = b.EffectivePaletteSHA256;
            boundary = b.ContextBoundary; colors = (ushort[])words.Clone();
        }
        public string Id { get { return id; } }
        public string Engine { get { return engine; } }
        public string BindingSHA256 { get { return fingerprint; } }
        public string PaletteRangeSHA256 { get { return originalHash; } }
        public string EffectivePaletteSHA256 { get { return effectiveHash; } }
        public string ContextBoundary { get { return boundary; } }
        public int Bank { get { return bank; } }
        public int LogicalBank { get { return logicalBank; } }
        public int DestinationOffset { get { return destination; } }
        public ushort[] Colors { get { return (ushort[])colors.Clone(); } }
        public int DecodeIndex(int index)
        {
            Check(index >= 0 && index < 16, "Palette index exceeds the verified 4bpp bank.");
            return index == 0 ? 0 : DqixGraphics.Color555(colors[index]);
        }
        public Bitmap RenderTiles(DqixGraphics.Tiles tiles)
        {
            Check(tiles != null && tiles.Bits == 4 && !tiles.Linear && !tiles.VramTransfer &&
                tiles.Width > 0 && tiles.Height > 0 && tiles.Width <= 1024 && tiles.Height <= 1024 &&
                tiles.Count <= 262144 && tiles.Count == (long)tiles.Width * tiles.Height &&
                tiles.Pixels != null && tiles.Pixels.Length == (long)tiles.Count * 32,
                "Verified palette rendering requires exact native 4bpp tile geometry.");
            var palette = new DqixGraphics.NitroPalette {
                Bits = 4, Extended = false, Banks = new[] { bank },
                Colors = new[] { (ushort[])colors.Clone() }
            };
            return DqixGraphics.RenderTiles(tiles, palette, bank);
        }
    }
    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException(message);
    }
    static void Bounds(byte[] b, int offset, int length)
    {
        Check(b != null && offset >= 0 && length >= 0 && offset <= b.Length - length, "Source range exceeds its bound bytes.");
    }
    static int U16(byte[] b, int p) { Bounds(b, p, 2); return b[p] | b[p + 1] << 8; }
    static int U32(byte[] b, int p) { Bounds(b, p, 4); return checked((int)BitConverter.ToUInt32(b, p)); }
    static byte[] Slice(byte[] b, int p, int n)
    {
        Bounds(b, p, n); byte[] result = new byte[n]; Buffer.BlockCopy(b, p, result, 0, n); return result;
    }
    static void Fingerprint(string value)
    {
        Check(value != null && value.Length == 64, "Missing exact SHA256 fingerprint.");
        foreach (char c in value) Check(Uri.IsHexDigit(c), "Invalid SHA256 fingerprint.");
    }
    static void Verify(byte[] bytes, string expected)
    {
        Fingerprint(expected);
        Check(String.Equals(DqixGpcVerifier.Hash(bytes), expected, StringComparison.OrdinalIgnoreCase), "Source/member/range fingerprint differs.");
    }
    static byte[] Resource(Source source, IDictionary<string, byte[]> resources)
    {
        Check(source != null && !String.IsNullOrEmpty(source.Id) && source.Members != null &&
            source.Members.Length <= 8, "Missing explicit source/container contract.");
        byte[] original;
        Check(resources.TryGetValue(source.Id, out original) && original != null && original.Length <= 128 * 1024 * 1024,
            "Required source is absent or excessive.");
        byte[] data = (byte[])original.Clone();
        Verify(data, source.SHA256);
        foreach (Member step in source.Members)
        {
            Check(step != null && !String.IsNullOrEmpty(step.Name) && step.Index >= 0 &&
                step.Offset >= 0 && step.StoredLength > 0 && step.DecodedLength > 0,
                "Missing exact named/indexed member range.");
            if (step.Kind == "gpc")
            {
                var archive = DqixGpcVerifier.Read(data);
                DqixGpcVerifier.Member selected = null;
                foreach (var member in archive.Members)
                    if (member.Name == step.Name)
                    {
                        Check(selected == null, "Ambiguous named GPC member."); selected = member;
                    }
                Check(selected != null && selected.Index == step.Index && selected.Offset == step.Offset &&
                    selected.StoredLength == step.StoredLength && selected.Data.Length == step.DecodedLength,
                    "GPC member identity/range differs.");
                data = selected.Data;
            }
            else if (step.Kind == "pac")
            {
                DqixGraphics.PacEntry selected = null;
                foreach (var member in DqixGraphics.ReadPac(data))
                    if (member.Name == step.Name)
                    {
                        Check(selected == null, "Ambiguous named PAC member."); selected = member;
                    }
                Check(selected != null && selected.Index == step.Index && selected.DataOffset == step.Offset &&
                    selected.Data.Length == step.StoredLength && selected.Data.Length == step.DecodedLength,
                    "PAC member identity/range differs.");
                data = selected.Data;
            }
            else throw new InvalidDataException("Unsupported explicit container mechanism.");
            Verify(data, step.SHA256);
        }
        return data;
    }
    static int ConsumerBank(Consumer consumer, IDictionary<string, byte[]> resources)
    {
        Check(consumer != null, "Missing source-bound palette consumer.");
        byte[] bytes = Resource(consumer.Source, resources);
        if (consumer.Kind == "u16-bank-table")
        {
            Check(consumer.Cell == 0 && consumer.Part == 0 && consumer.Mapping == 0 &&
                consumer.Offset % 2 == 0, "Invalid explicit bank-table contract.");
            int bank = U16(bytes, consumer.Offset);
            Check(bank <= 15, "Explicit bank-table value exceeds standard OBJ banks.");
            return bank;
        }
        Check(consumer.Kind == "ncer-oam" && bytes.Length >= 16 &&
            Encoding.ASCII.GetString(bytes, 0, 4) == "RECN", "Unsupported palette consumer mechanism.");
        int block = U16(bytes, 12);
        Bounds(bytes, block, 24);
        Check(Encoding.ASCII.GetString(bytes, block, 4) == "KBEC", "NCER lacks CEBK.");
        int end = checked(block + U32(bytes, block + 4)), data = block + 8;
        Bounds(bytes, block, end - block);
        int count = U16(bytes, data), type = U16(bytes, data + 2), mapping = U32(bytes, data + 8);
        Check(type == 0 && mapping >= 0 && mapping <= 3 && mapping == consumer.Mapping &&
            consumer.Cell >= 0 && consumer.Cell < count, "Unsupported or mismatched NCER cell/mapping.");
        int table = checked(data + U32(bytes, data + 4)), oam = checked(table + count * 8);
        Check(table >= data + 12 && oam <= end, "NCER cell table exceeds CEBK.");
        int record = table + consumer.Cell * 8, objects = U16(bytes, record);
        Check(objects > 0 && objects <= 128 && consumer.Part >= 0 && consumer.Part < objects, "NCER object selection exceeds cell.");
        int start = checked(oam + U32(bytes, record + 4));
        Check(start >= oam && (long)start + objects * 6 <= end, "NCER OAM range exceeds CEBK.");
        int p = checked(start + consumer.Part * 6);
        Check(consumer.Offset == p + 4, "Consumer field is not the selected NCER attr2.");
        int a = U16(bytes, p);
        Check((a & 0x2f00) == 0 && (a >> 14) < 3, "Only enabled normal non-affine 4bpp OAM consumers are supported.");
        return U16(bytes, p + 4) >> 12;
    }
    static byte[] WordBytes(ushort[] words)
    {
        byte[] bytes = new byte[words.Length * 2];
        for (int i = 0; i < words.Length; i++) { bytes[i * 2] = (byte)words[i]; bytes[i * 2 + 1] = (byte)(words[i] >> 8); }
        return bytes;
    }
    static void RequireEvidence(string id, Dictionary<string, Evidence> evidence)
    {
        Check(!String.IsNullOrEmpty(id) && evidence.ContainsKey(id), "Missing consumer/engine/patch evidence fingerprint.");
    }
    static Source Snapshot(Source s)
    {
        if (s == null) return null;
        return new Source { Id = s.Id, SHA256 = s.SHA256,
            Members = s.Members == null ? null : Array.ConvertAll(s.Members, m => m == null ? null : new Member {
                Kind = m.Kind, Name = m.Name, SHA256 = m.SHA256, Index = m.Index, Offset = m.Offset,
                StoredLength = m.StoredLength, DecodedLength = m.DecodedLength }) };
    }
    static Binding Snapshot(Binding b)
    {
        return new Binding {
            Id = b.Id, Engine = b.Engine, Memory = b.Memory, IndexZero = b.IndexZero, Encoding = b.Encoding,
            ContextBoundary = b.ContextBoundary, ConsumerEvidenceId = b.ConsumerEvidenceId,
            EngineEvidenceId = b.EngineEvidenceId, PatchEvidenceId = b.PatchEvidenceId, Palette = Snapshot(b.Palette),
            Consumer = b.Consumer == null ? null : new Consumer { Kind = b.Consumer.Kind, Source = Snapshot(b.Consumer.Source),
                Cell = b.Consumer.Cell, Part = b.Consumer.Part, Offset = b.Consumer.Offset, Mapping = b.Consumer.Mapping },
            Evidence = b.Evidence == null ? null : Array.ConvertAll(b.Evidence, e => e == null ? null : new Evidence {
                Id = e.Id, SourceId = e.SourceId, SHA256 = e.SHA256 }),
            StoredBankIndex = b.StoredBankIndex, LogicalBank = b.LogicalBank, HardwareBank = b.HardwareBank,
            UploadBase = b.UploadBase, DestinationOffset = b.DestinationOffset, PaletteOffset = b.PaletteOffset,
            PaletteLength = b.PaletteLength, PaletteRangeSHA256 = b.PaletteRangeSHA256,
            EffectivePaletteSHA256 = b.EffectivePaletteSHA256, PatchContract = b.PatchContract,
            RequiredPatchIds = b.RequiredPatchIds == null ? null : (string[])b.RequiredPatchIds.Clone(),
            Patches = b.Patches == null ? null : Array.ConvertAll(b.Patches, p => p == null ? null : new Patch {
                Id = p.Id, EvidenceId = p.EvidenceId, RangeSHA256 = p.RangeSHA256, Source = Snapshot(p.Source),
                Offset = p.Offset, Length = p.Length, FirstColor = p.FirstColor })
        };
    }
    public static VerifiedPaletteContext Resolve(string contextId, Binding[] bindings,
        string approvedBindingSHA256, IDictionary<string, byte[]> resources)
    {
        Check(!String.IsNullOrEmpty(contextId) && bindings != null && resources != null, "Select one explicit approved context.");
        Binding selected = null;
        foreach (Binding b in bindings) if (b != null && b.Id == contextId)
        {
            Check(selected == null, "Ambiguous context identity."); selected = b;
        }
        Check(selected != null, "Explicit context is absent.");
        selected = Snapshot(selected);
        Fingerprint(approvedBindingSHA256);
        string actualBinding = ComputeBinding(selected);
        Check(String.Equals(actualBinding, approvedBindingSHA256, StringComparison.OrdinalIgnoreCase), "Context differs from the independently approved binding pin.");
        Check((selected.Engine == "main" || selected.Engine == "sub") && selected.Memory == "standard-obj" &&
            selected.IndexZero == "transparent" && selected.Encoding == "rgb555-le16" &&
            !String.IsNullOrEmpty(selected.ContextBoundary), "Unsupported or incomplete engine/color/alpha/context contract.");
        Check(selected.Evidence != null && selected.Evidence.Length > 0 && selected.Evidence.Length <= 64, "Missing context evidence.");
        var evidence = new Dictionary<string, Evidence>(StringComparer.Ordinal);
        foreach (Evidence e in selected.Evidence)
        {
            Check(e != null && !String.IsNullOrEmpty(e.Id) && !String.IsNullOrEmpty(e.SourceId) && !evidence.ContainsKey(e.Id), "Ambiguous context evidence.");
            byte[] input;
            Check(resources.TryGetValue(e.SourceId, out input) && input != null && input.Length <= 128 * 1024 * 1024,
                "Context evidence bytes are absent or excessive.");
            Verify((byte[])input.Clone(), e.SHA256); evidence.Add(e.Id, e);
        }
        RequireEvidence(selected.ConsumerEvidenceId, evidence);
        RequireEvidence(selected.EngineEvidenceId, evidence);
        RequireEvidence(selected.PatchEvidenceId, evidence);
        Check(selected.UploadBase >= 0 && selected.UploadBase % 32 == 0 && selected.LogicalBank >= 0 &&
            selected.LogicalBank < 16 && selected.HardwareBank >= 0 && selected.HardwareBank < 16 &&
            (long)selected.UploadBase + selected.LogicalBank * 32 == selected.DestinationOffset &&
            selected.DestinationOffset == selected.HardwareBank * 32 && selected.DestinationOffset <= 480,
            "Palette upload/engine bank mapping exceeds standard OBJ or differs from consumer.");
        Check(ConsumerBank(selected.Consumer, resources) == selected.HardwareBank, "Original consumer selects a different hardware palette bank.");
        byte[] native = Resource(selected.Palette, resources);
        DqixGraphics.NitroPalette parsed = DqixGraphics.ReadNclr(native);
        Check(parsed.Bits == 4 && !parsed.Extended && selected.StoredBankIndex >= 0 &&
            selected.StoredBankIndex < parsed.Banks.Length && parsed.Banks[selected.StoredBankIndex] == selected.LogicalBank,
            "PLTT/PCMP stored-to-logical bank mapping differs.");
        int blockOffset = U16(native, 12), dataOffset = -1;
        for (int i = 0; i < U16(native, 14); i++)
        {
            if (Encoding.ASCII.GetString(native, blockOffset, 4) == "TTLP")
                dataOffset = checked(blockOffset + 8 + U32(native, blockOffset + 20));
            blockOffset = checked(blockOffset + U32(native, blockOffset + 4));
        }
        Check(dataOffset >= 0 && selected.PaletteLength == 32 &&
            selected.PaletteOffset == (long)dataOffset + selected.StoredBankIndex * 32,
            "Selected native palette range is not its exact stored bank.");
        byte[] originalRange = Slice(native, selected.PaletteOffset, selected.PaletteLength);
        Verify(originalRange, selected.PaletteRangeSHA256);
        ushort[] words = (ushort[])parsed.Colors[selected.StoredBankIndex].Clone();
        Verify(WordBytes(words), selected.PaletteRangeSHA256);
        Check(selected.Patches != null && selected.RequiredPatchIds != null &&
            selected.Patches.Length <= 16 && selected.RequiredPatchIds.Length == selected.Patches.Length,
            "Missing or incomplete runtime patch contract.");
        if (selected.PatchContract == "none")
            Check(selected.Patches.Length == 0, "No-patches context contains an unapproved patch.");
        else Check(selected.PatchContract == "ordered-source-patches" && selected.Patches.Length > 0,
            "Runtime patch state is unresolved.");
        var patchIds = new HashSet<string>(StringComparer.Ordinal);
        var touched = new HashSet<int>();
        for (int i = 0; i < selected.Patches.Length; i++)
        {
            Patch patch = selected.Patches[i];
            Check(patch != null && !String.IsNullOrEmpty(patch.Id) && patchIds.Add(patch.Id) &&
                patch.Id == selected.RequiredPatchIds[i], "Required runtime patch is missing, duplicated or reordered.");
            RequireEvidence(patch.EvidenceId, evidence);
            Check(patch.Offset >= 0 && patch.Offset % 2 == 0 && patch.Length > 0 && patch.Length % 2 == 0 &&
                patch.FirstColor >= 0 && (long)patch.FirstColor + patch.Length / 2 <= 16, "Runtime patch range exceeds verified bank.");
            byte[] patchBytes = Slice(Resource(patch.Source, resources), patch.Offset, patch.Length);
            Verify(patchBytes, patch.RangeSHA256);
            for (int j = 0; j < patch.Length / 2; j++)
            {
                int index = patch.FirstColor + j;
                Check(touched.Add(index), "Overlapping runtime patches require a separately resolved contract.");
                words[index] = (ushort)U16(patchBytes, j * 2);
            }
        }
        Verify(WordBytes(words), selected.EffectivePaletteSHA256);
        Check(String.Equals(ComputeBinding(selected), actualBinding, StringComparison.OrdinalIgnoreCase), "Binding changed while resolving.");
        return new VerifiedPaletteContext(selected, actualBinding, words);
    }
    static void Text(BinaryWriter w, string value)
    {
        w.Write(value != null); if (value != null) w.Write(value);
    }
    static void WriteSource(BinaryWriter w, Source s)
    {
        w.Write(s != null); if (s == null) return;
        Text(w, s.Id); Text(w, s.SHA256);
        w.Write(s.Members == null ? -1 : s.Members.Length);
        if (s.Members != null) foreach (Member m in s.Members)
        {
            w.Write(m != null); if (m == null) continue;
            Text(w, m.Kind); Text(w, m.Name); Text(w, m.SHA256);
            w.Write(m.Index); w.Write(m.Offset); w.Write(m.StoredLength); w.Write(m.DecodedLength);
        }
    }
    // This computes a candidate fingerprint; only a concrete source-proof producer can approve it.
    public static string ComputeBinding(Binding b)
    {
        Check(b != null, "Missing context binding.");
        using (var stream = new MemoryStream())
        using (var w = new BinaryWriter(stream, new UTF8Encoding(false)))
        {
            w.Write(1); Text(w, b.Id); Text(w, b.Engine); Text(w, b.Memory); Text(w, b.IndexZero);
            Text(w, b.Encoding); Text(w, b.ContextBoundary); Text(w, b.ConsumerEvidenceId);
            Text(w, b.EngineEvidenceId); Text(w, b.PatchEvidenceId); WriteSource(w, b.Palette);
            w.Write(b.Consumer != null);
            if (b.Consumer != null)
            {
                Text(w, b.Consumer.Kind); WriteSource(w, b.Consumer.Source);
                w.Write(b.Consumer.Cell); w.Write(b.Consumer.Part); w.Write(b.Consumer.Offset); w.Write(b.Consumer.Mapping);
            }
            w.Write(b.Evidence == null ? -1 : b.Evidence.Length);
            if (b.Evidence != null) foreach (Evidence e in b.Evidence)
            {
                w.Write(e != null); if (e == null) continue;
                Text(w, e.Id); Text(w, e.SourceId); Text(w, e.SHA256);
            }
            w.Write(b.StoredBankIndex); w.Write(b.LogicalBank); w.Write(b.HardwareBank);
            w.Write(b.UploadBase); w.Write(b.DestinationOffset); w.Write(b.PaletteOffset); w.Write(b.PaletteLength);
            Text(w, b.PaletteRangeSHA256); Text(w, b.EffectivePaletteSHA256); Text(w, b.PatchContract);
            w.Write(b.RequiredPatchIds == null ? -1 : b.RequiredPatchIds.Length);
            if (b.RequiredPatchIds != null) foreach (string id in b.RequiredPatchIds) Text(w, id);
            w.Write(b.Patches == null ? -1 : b.Patches.Length);
            if (b.Patches != null) foreach (Patch p in b.Patches)
            {
                w.Write(p != null); if (p == null) continue;
                Text(w, p.Id); Text(w, p.EvidenceId); Text(w, p.RangeSHA256); WriteSource(w, p.Source);
                w.Write(p.Offset); w.Write(p.Length); w.Write(p.FirstColor);
            }
            w.Flush(); return DqixGpcVerifier.Hash(stream.ToArray());
        }
    }
    // Wires NewDevelopmentLead #7 (func_0204b620): 32-column tilemap copy
    // where 0xffff preserves entries, otherwise upper 4 bank bits are replaced.
    // Opt-in only; existing render path is unchanged. Caller passes explicit bank.
    public static void CopyTilemapWithBank(ushort[] destination, ushort[] source, int paletteSelector)
    {
        DqixPaletteBankRule.CopyTilemap(destination, source, paletteSelector);
    }
}
