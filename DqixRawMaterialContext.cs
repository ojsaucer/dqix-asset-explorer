using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

// Explicit original-index proof gate; ordinary Nitro Read() remains strict.
public static class DqixRawMaterialContext
{
    public sealed class Member
    {
        public string Format, DecodedSHA256, NameBytesHex;
        public int Index, Offset, Length, StoredOffset, StoredLength, CompressionType, DecodedLength;
        public uint CRC32;
    }
    public sealed class Step
    {
        public string ParentSHA256, ChildSHA256, Index;
        public Member MemberMetadata;
    }
    public sealed class Proof
    {
        public string RootPath, RootSHA256, LeafSHA256, IndexChain;
        public Step[] Steps;
    }
    static readonly Dictionary<string, byte[]> leaves = new Dictionary<string, byte[]>(StringComparer.Ordinal);
    static void Require(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
    static bool Same(string a, string b) { return String.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
    public static byte[] VerifyOriginalLeaf(string workspace, Proof proof)
    {
        Require(proof != null && proof.Steps != null && proof.Steps.Length > 0 && proof.Steps.Length <= 8,
            "Missing bounded original index proof.");
        string root = Path.GetFullPath(workspace).TrimEnd('\\');
        Require(!String.IsNullOrEmpty(proof.RootPath), "Missing original root path.");
        string path = Path.GetFullPath(Path.Combine(root, proof.RootPath));
        Require(path.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase), "Original source escapes workspace.");
        for (string p = path; !String.IsNullOrEmpty(p); p = Path.GetDirectoryName(p))
            Require((File.GetAttributes(p) & FileAttributes.ReparsePoint) == 0, "Linked original source is unsupported.");
        Require(new FileInfo(path).Length <= 128 * 1024 * 1024, "Original source exceeds bounded raw-proof budget.");
        byte[] current = File.ReadAllBytes(path);
        Require(Same(DqixAssetContainers.Hash(current), proof.RootSHA256), "Original root hash differs.");
        Require(String.Join("/", proof.Steps.Select(s => s.Index)) == proof.IndexChain, "Original index chain differs.");
        string key = DqixAssetContainers.Hash(System.Text.Encoding.UTF8.GetBytes(
            root + "\n" + new JavaScriptSerializer().Serialize(proof)));
        lock (leaves) { byte[] saved; if (leaves.TryGetValue(key, out saved)) return (byte[])saved.Clone(); }
        foreach (Step step in proof.Steps)
        {
            Require(step != null && step.MemberMetadata != null && Same(DqixAssetContainers.Hash(current), step.ParentSHA256),
                "Original parent identity differs.");
            var m = step.MemberMetadata;
            Require(step.Index == m.Index.ToString(System.Globalization.CultureInfo.InvariantCulture), "Member index differs.");
            if (m.Format == "NARC")
            {
                var matches = DqixAssetContainers.ReadNarc(current).Where(n => n.Index == m.Index).ToArray();
                Require(matches.Length == 1 && matches[0].Offset == m.Offset && matches[0].Length == m.Length,
                    "Original NARC member range differs.");
                current = matches[0].Data;
            }
            else if (m.Format == "GPC2")
            {
                var matches = DqixGpcVerifier.Read(current).Members.Where(n => n.Index == m.Index).ToArray();
                Require(matches.Length == 1 && matches[0].Offset == m.StoredOffset && matches[0].StoredLength == m.StoredLength &&
                    matches[0].CompressionType == m.CompressionType && matches[0].CRC == m.CRC32 &&
                    BitConverter.ToString(matches[0].NameBytes).Replace("-", "") == m.NameBytesHex,
                    "Original GPC member identity differs.");
                current = matches[0].Data;
                Require(current.Length == m.DecodedLength, "Original GPC decoded length differs.");
            }
            else if (m.Format == "LZ10")
            {
                Require(m.Index == 0, "LZ10 pseudo-member index differs.");
                current = DqixAssetContainers.DecodeLz10(current);
                Require(current.Length == m.DecodedLength, "Original LZ10 length differs.");
            }
            else throw new InvalidDataException("Unsupported explicit original-proof wrapper: " + m.Format);
            Require(Same(DqixAssetContainers.Hash(current), step.ChildSHA256) &&
                Same(step.ChildSHA256, m.DecodedSHA256), "Original child hash differs.");
        }
        Require(Same(DqixAssetContainers.Hash(current), proof.LeafSHA256), "Original leaf identity differs.");
        Require(current.Length <= 1024 * 1024, "Original leaf exceeds raw-proof budget.");
        lock (leaves) { if (leaves.Count < 64) leaves[key] = (byte[])current.Clone(); }
        return current;
    }
}
