<#
.SYNOPSIS
Real-checkpoint audit of the universal resource inventory.
.DESCRIPTION
Validates the shared resource accounting contract on the accepted USA ROM and its canonical
universal inventory: reconciliation identities, every count, duplicate links, container
accounting, PDR, byte partition and unexplored bytes, structural source locations (VSL),
and a full byte reslice hash check of every entry. The reslice check reads the ROM and
walks the recorded parent, offset and size, applying only the recorded LZ10/LZ11 wrapper or
GPC container transform with an independent decoder, then hashes the result.

This suite is real-checkpoint (it needs the accepted ROM and its inventory) and is not in
the ROM-free gate. It writes nothing except an optional JSON receipt to -Receipt.
#>
[CmdletBinding()]
param(
    [string]$RomPath = '',
    [string]$Inventory = '',
    [string]$Workspace = '',
    [string]$Receipt = ''
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($RomPath)) { $RomPath = [string]$env:DQIX_ROM }
if ([string]::IsNullOrWhiteSpace($RomPath)) { $RomPath = [string]$env:DQIX_ROM_PATH }
if ([string]::IsNullOrWhiteSpace($Workspace)) { $Workspace = [string]$env:DQIX_WORKSPACE }
if ([string]::IsNullOrWhiteSpace($Inventory) -and -not [string]::IsNullOrWhiteSpace($Workspace)) {
    $candidate = Join-Path $Workspace 'UNIVERSAL_INVENTORY\universal-inventory.json'
    if (Test-Path -LiteralPath $candidate -PathType Leaf) { $Inventory = $candidate }
    else {
        $builds = @(Get-ChildItem -LiteralPath $Workspace -Directory -Filter 'b-*' -Recurse -Depth 2 -ErrorAction SilentlyContinue |
            Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName 'UNIVERSAL_INVENTORY\universal-inventory.json') -PathType Leaf })
        if ($builds.Count -ge 1) { $Inventory = Join-Path $builds[0].FullName 'UNIVERSAL_INVENTORY\universal-inventory.json' }
    }
}
if ([string]::IsNullOrWhiteSpace($Inventory) -and -not [string]::IsNullOrWhiteSpace($RomPath)) {
    $parent = Split-Path -Parent $RomPath
    $known = Join-Path $parent 'inv-run1\universal-inventory.json'
    if (Test-Path -LiteralPath $known -PathType Leaf) { $Inventory = $known }
}
if ([string]::IsNullOrWhiteSpace($RomPath) -or -not (Test-Path -LiteralPath $RomPath -PathType Leaf)) {
    Write-Output "NOT RUN: real ROM not found (-RomPath or DQIX_ROM): $RomPath"
    exit 2
}
if ([string]::IsNullOrWhiteSpace($Inventory) -or -not (Test-Path -LiteralPath $Inventory -PathType Leaf)) {
    Write-Output "NOT RUN: universal inventory not found (-Inventory or -Workspace): $Inventory"
    exit 2
}
$RomPath = (Resolve-Path -LiteralPath $RomPath).Path
$Inventory = (Resolve-Path -LiteralPath $Inventory).Path
if (-not [string]::IsNullOrWhiteSpace($Workspace)) {
    if (-not (Test-Path -LiteralPath $Workspace -PathType Container)) { throw "Workspace not found: $Workspace" }
    $Workspace = (Resolve-Path -LiteralPath $Workspace).Path
}
$Summary = Join-Path (Split-Path -Parent $Inventory) 'universal-inventory-summary.json'
if (-not (Test-Path -LiteralPath $Summary -PathType Leaf)) { throw "Summary not found beside inventory: $Summary" }

Add-Type -ReferencedAssemblies @('System.Core', 'System.Web.Extensions') -TypeDefinition @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

public static class QaUniversalInventoryRealAudit
{
    sealed class Row
    {
        public string Id, Layer, Parent, Format, Parsing, Ident, Category, Sha, Dup, WsPath, Path, Availability;
        public long Off, Cs, Size, Ds, Children, Depth;
    }

    sealed class Audit
    {
        public readonly List<string> Failures = new List<string>();
        public readonly List<string> Notes = new List<string>();
        public int Checks;
        public int Failed;

        public void Check(bool ok, string name, string detail)
        {
            Checks++;
            if (ok) return;
            Failed++;
            if (Failures.Count < 40) Failures.Add(name + (String.IsNullOrEmpty(detail) ? "" : ": " + detail));
        }
    }

    static Dictionary<string, object> D(object o) { return (Dictionary<string, object>)o; }
    static string Str(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) && v != null ? Convert.ToString(v) : ""; }
    static long Num(Dictionary<string, object> d, string k) { object v; if (!d.TryGetValue(k, out v) || v == null) return -1; try { return Convert.ToInt64(v); } catch { return -1; } }
    static bool Flag(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) && v is bool && (bool)v; }
    static Dictionary<string, object> Sub(Dictionary<string, object> d, string k) { object v; if (!d.TryGetValue(k, out v) || v == null) return new Dictionary<string, object>(); return v as Dictionary<string, object> ?? new Dictionary<string, object>(); }

    static string Sha256(byte[] bytes)
    {
        using (SHA256 sha = SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(bytes);
            StringBuilder text = new StringBuilder(64);
            foreach (byte value in hash) text.Append(value.ToString("x2"));
            return text.ToString();
        }
    }

    static string Sha256File(string path)
    {
        using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (SHA256 sha = SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(stream);
            StringBuilder text = new StringBuilder(64);
            foreach (byte value in hash) text.Append(value.ToString("x2"));
            return text.ToString();
        }
    }

    static bool IsLowerHash(string text)
    {
        if (text == null || text.Length != 64) return false;
        for (int i = 0; i < 64; i++) { char c = text[i]; if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false; }
        return true;
    }

    // Independent Nitro LZ10/LZ11 decoder, following the recorded wrapper format.
    static byte[] LzDecode(byte[] input)
    {
        if (input == null || input.Length < 4) throw new InvalidDataException("LZ input too short.");
        byte type = input[0];
        if (type == 0x10)
        {
            int size = input[1] | input[2] << 8 | input[3] << 16;
            if (size <= 0 || size > 16 * 1024 * 1024) throw new InvalidDataException("Invalid LZ10 size.");
            byte[] output = new byte[size];
            int ip = 4, op = 0;
            while (op < size)
            {
                if (ip >= input.Length) throw new InvalidDataException("LZ10 flags truncated.");
                int flags = input[ip++];
                for (int bit = 7; bit >= 0 && op < size; bit--)
                {
                    if ((flags & (1 << bit)) == 0)
                    {
                        if (ip >= input.Length) throw new InvalidDataException("LZ10 literal truncated.");
                        output[op++] = input[ip++];
                    }
                    else
                    {
                        if (ip + 1 >= input.Length) throw new InvalidDataException("LZ10 backref truncated.");
                        int a = input[ip++], b = input[ip++];
                        int length = (a >> 4) + 3;
                        int distance = ((a & 0x0F) << 8 | b) + 1;
                        if (distance > op || length > size - op) throw new InvalidDataException("LZ10 backref bounds.");
                        for (int j = 0; j < length; j++) { output[op] = output[op - distance]; op++; }
                    }
                }
            }
            return output;
        }
        if (type == 0x11)
        {
            int size = input[1] | input[2] << 8 | input[3] << 16;
            int start = 4;
            if (size == 0)
            {
                if (input.Length < 8) throw new InvalidDataException("LZ11 extended header truncated.");
                long extended = (uint)(input[4] | input[5] << 8 | input[6] << 16 | input[7] << 24);
                if (extended <= 0 || extended > 16 * 1024 * 1024) throw new InvalidDataException("Invalid LZ11 size.");
                size = (int)extended; start = 8;
            }
            if (size <= 0 || size > 16 * 1024 * 1024) throw new InvalidDataException("Invalid LZ11 size.");
            byte[] output = new byte[size];
            int ip = start, op = 0;
            while (op < size)
            {
                if (ip >= input.Length) throw new InvalidDataException("LZ11 flags truncated.");
                int flags = input[ip++];
                for (int bit = 7; bit >= 0 && op < size; bit--)
                {
                    if ((flags & (1 << bit)) == 0)
                    {
                        if (ip >= input.Length) throw new InvalidDataException("LZ11 literal truncated.");
                        output[op++] = input[ip++];
                    }
                    else
                    {
                        if (ip >= input.Length) throw new InvalidDataException("LZ11 backref truncated.");
                        int b0 = input[ip++];
                        int length;
                        int distance;
                        int form = b0 >> 4;
                        if (form >= 2)
                        {
                            if (ip >= input.Length) throw new InvalidDataException("LZ11 backref truncated.");
                            int b1 = input[ip++];
                            length = form + 1;
                            distance = ((b0 & 0x0F) << 8 | b1) + 1;
                        }
                        else if (form == 0)
                        {
                            if (ip + 1 >= input.Length) throw new InvalidDataException("LZ11 backref truncated.");
                            int b1 = input[ip++];
                            int b2 = input[ip++];
                            length = (((b0 & 0x0F) << 4) | (b1 >> 4)) + 0x11;
                            distance = ((b1 & 0x0F) << 8 | b2) + 1;
                        }
                        else
                        {
                            if (ip + 2 >= input.Length) throw new InvalidDataException("LZ11 backref truncated.");
                            int b1 = input[ip++], b2 = input[ip++], b3 = input[ip++];
                            length = (((b0 & 0x0F) << 12) | (b1 << 4) | (b2 >> 4)) + 0x111;
                            distance = ((b2 & 0x0F) << 8 | b3) + 1;
                        }
                        if (distance > op || length > size - op) throw new InvalidDataException("LZ11 backref bounds.");
                        for (int j = 0; j < length; j++) { output[op] = output[op - distance]; op++; }
                    }
                }
            }
            return output;
        }
        throw new InvalidDataException("Unknown LZ type: " + type.ToString("X2"));
    }

    // Independent GPC container member decoder (methods 0..4), the recorded container transform.
    static byte[] GpcDecode(byte[] bytes)
    {
        const int Limit = 128 * 1024 * 1024;
        if (bytes == null || bytes.Length < 4) throw new InvalidDataException("GPC member too short.");
        if (bytes.Length > Limit) throw new InvalidDataException("Compressed input exceeds the bounded limit.");
        uint prefix = (uint)(bytes[0] | bytes[1] << 8 | bytes[2] << 16 | bytes[3] << 24);
        int method = (int)(prefix & 7);
        int length = (int)(prefix >> 3);
        if (method > 4 || length < 0 || length > Limit) throw new InvalidDataException("Unsupported GPC compression type or size.");
        byte[] output = new byte[length];
        int source = 4, target = 0;
        if (method == 0)
        {
            if (source + length > bytes.Length) throw new InvalidDataException("GPC range is outside the source.");
            Buffer.BlockCopy(bytes, source, output, 0, length);
            source += length;
        }
        else if (method == 1)
        {
            while (target < length)
            {
                if (source >= bytes.Length) throw new InvalidDataException("GPC LZ flags truncated.");
                int flags = bytes[source++];
                for (int bit = 7; bit >= 0 && target < length; bit--)
                {
                    if ((flags & (1 << bit)) == 0)
                    {
                        if (source >= bytes.Length) throw new InvalidDataException("GPC LZ literal truncated.");
                        output[target++] = bytes[source++];
                    }
                    else
                    {
                        if (source + 1 >= bytes.Length) throw new InvalidDataException("GPC LZ backref truncated.");
                        int first = bytes[source++], second = bytes[source++];
                        int count = (first >> 4) + 3;
                        int distance = ((first & 15) << 8 | second) + 1;
                        if (distance > target || count > length - target) throw new InvalidDataException("Invalid proprietary LZ backreference.");
                        for (int i = 0; i < count; i++) { output[target] = output[target - distance]; target++; }
                    }
                }
            }
        }
        else if (method == 2 || method == 3)
        {
            if (source >= bytes.Length) throw new InvalidDataException("GPC Huffman tree missing.");
            int treeStart = source;
            int treeLength = (bytes[source] + 1) * 2;
            if (treeStart + treeLength > bytes.Length) throw new InvalidDataException("GPC Huffman tree truncated.");
            source += treeLength;
            int node = 1, available = 0, nibble = 0;
            uint bits = 0;
            while (target < length)
            {
                if (available == 0)
                {
                    if (source + 4 > bytes.Length) throw new InvalidDataException("GPC Huffman bits truncated.");
                    bits = (uint)(bytes[source] | bytes[source + 1] << 8 | bytes[source + 2] << 16 | bytes[source + 3] << 24);
                    source += 4; available = 32;
                }
                int branch = (int)(bits >> 31); bits <<= 1; available--;
                if (node <= 0 || node >= treeLength) throw new InvalidDataException("Invalid Huffman tree node.");
                int descriptor = bytes[treeStart + node];
                int child = (node & ~1) + ((descriptor & 63) + 1) * 2 + branch;
                if (child >= treeLength) throw new InvalidDataException("Huffman child is outside the tree.");
                if ((descriptor & (branch == 0 ? 128 : 64)) == 0) { node = child; continue; }
                int value = bytes[treeStart + child]; node = 1;
                if (method == 3) output[target++] = (byte)value;
                else
                {
                    if (value >= 16) throw new InvalidDataException("Invalid four-bit Huffman symbol.");
                    if (nibble == 0) { output[target] = (byte)value; nibble = 1; }
                    else { output[target++] |= (byte)(value << 4); nibble = 0; }
                }
            }
        }
        else
        {
            while (target < length)
            {
                if (source >= bytes.Length) throw new InvalidDataException("GPC RLE control truncated.");
                int control = bytes[source++];
                int count = (control & 127) + ((control & 128) == 0 ? 1 : 3);
                if (count > length - target) throw new InvalidDataException("RLE run exceeds decoded size.");
                if ((control & 128) == 0)
                {
                    if (source + count > bytes.Length) throw new InvalidDataException("GPC RLE literal truncated.");
                    Buffer.BlockCopy(bytes, source, output, target, count); source += count; target += count;
                }
                else
                {
                    if (source >= bytes.Length) throw new InvalidDataException("GPC RLE value truncated.");
                    byte value = bytes[source++];
                    for (int i = 0; i < count; i++) output[target++] = value;
                }
            }
        }
        if (bytes.Length - source > 3) throw new InvalidDataException("Unexplained trailing compressed bytes.");
        return output;
    }

    sealed class Reslicer
    {
        readonly byte[] rom;
        readonly Dictionary<string, byte[]> payloads = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        readonly Queue<string> order = new Queue<string>();
        long cachedBytes;
        const long CacheCap = 512L * 1024 * 1024;

        public Reslicer(byte[] romBytes) { rom = romBytes; }

        public byte[] BytesOf(Row row, Dictionary<string, Row> byId)
        {
            if (row.Layer != "member")
            {
                if (row.Off < 0 || row.Cs < 0 || row.Off + row.Cs > rom.Length) throw new InvalidDataException("Top-level range outside the ROM.");
                byte[] slice = new byte[row.Cs];
                Buffer.BlockCopy(rom, (int)row.Off, slice, 0, (int)row.Cs);
                return slice;
            }
            Row parent;
            if (!byId.TryGetValue(row.Parent, out parent)) throw new InvalidDataException("Parent absent: " + row.Parent);
            byte[] parentPayload = PayloadOf(parent, byId);
            if (row.Off < 0 || row.Cs < 0 || row.Off + row.Cs > parentPayload.Length) throw new InvalidDataException("Member range outside the parent source.");
            byte[] stored = new byte[row.Cs];
            Buffer.BlockCopy(parentPayload, (int)row.Off, stored, 0, (int)row.Cs);
            bool gpcMember = (parent.Format == "GPC1" || parent.Format == "GPC2") && row.Cs != row.Size;
            if (gpcMember)
            {
                byte[] decoded = GpcDecode(stored);
                if (decoded.Length != row.Size) throw new InvalidDataException("GPC member decoded length " + decoded.Length + " differs from Size " + row.Size + ".");
                return decoded;
            }
            if (stored.Length != row.Size) throw new InvalidDataException("Member slice length " + stored.Length + " differs from Size " + row.Size + ".");
            return stored;
        }

        byte[] PayloadOf(Row row, Dictionary<string, Row> byId)
        {
            byte[] cached;
            if (payloads.TryGetValue(row.Id, out cached)) return cached;
            byte[] raw = BytesOf(row, byId);
            byte[] payload;
            if (row.Ds >= 0 && row.Ds != row.Size)
            {
                if (raw.Length >= 1 && (raw[0] == 0x10 || raw[0] == 0x11)) payload = LzDecode(raw);
                else if (row.Format == "GPC1" || row.Format == "GPC2") payload = GpcDecode(raw);
                else throw new InvalidDataException("Decompressed row has no recorded LZ or GPC transform.");
                if (payload.Length != row.Ds) throw new InvalidDataException("Decoded payload length " + payload.Length + " differs from DecompressedSize " + row.Ds + ".");
            }
            else
            {
                payload = raw;
                if (payload.Length != row.Size) throw new InvalidDataException("Payload length " + payload.Length + " differs from Size " + row.Size + ".");
            }
            if (row.Children > 0)
            {
                payloads[row.Id] = payload;
                order.Enqueue(row.Id);
                cachedBytes += payload.Length;
                while (cachedBytes > CacheCap && order.Count > 1)
                {
                    string old = order.Dequeue();
                    byte[] evicted;
                    if (payloads.TryGetValue(old, out evicted)) { cachedBytes -= evicted.Length; payloads.Remove(old); }
                }
            }
            return payload;
        }
    }

    public static string Run(string romPath, string inventoryPath, string summaryPath, string workspace)
    {
        Stopwatch watch = Stopwatch.StartNew();
        Audit a = new Audit();
        byte[] rom = File.ReadAllBytes(romPath);
        string romHash = Sha256(rom);
        string invHash = Sha256File(inventoryPath);
        string sumHash = Sha256File(summaryPath);

        JavaScriptSerializer serializer = new JavaScriptSerializer();
        serializer.MaxJsonLength = int.MaxValue;
        Dictionary<string, object> root = D(serializer.DeserializeObject(File.ReadAllText(inventoryPath)));
        Dictionary<string, object> summaryRoot = D(serializer.DeserializeObject(File.ReadAllText(summaryPath)));
        Dictionary<string, object> s = Sub(summaryRoot, "Summary");

        a.Check(Str(root, "Kind") == "dqix-universal-resource-inventory" && Num(root, "SchemaVersion") == 1, "Inventory header is schema 1 universal inventory", Str(root, "Kind"));
        a.Check(Str(summaryRoot, "Kind") == "dqix-universal-resource-inventory-summary", "Summary header kind", Str(summaryRoot, "Kind"));
        Dictionary<string, object> romMeta = Sub(summaryRoot, "Rom");
        a.Check(Str(romMeta, "SHA256") == romHash && Num(romMeta, "Bytes") == rom.Length, "Summary ROM identity equals the ROM read now", Str(romMeta, "SHA256"));
        a.Check(romHash == "a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32" && rom.Length == 268435456L, "ROM is the accepted USA YDQE image", romHash + " " + rom.Length);
        a.Check(invHash == "7087e3127c6aecfd869ce169265015d9a40b070720e561fa71a73e263dfd4802", "Inventory SHA-256 is the canonical accepted inventory", invHash);
        a.Check(sumHash == "dc01556b60e4e5676280162da8966fe35cb5f21ad5d70f00144d7c2468c72c45", "Summary SHA-256 is the canonical accepted summary", sumHash);

        object[] rawEntries = ((IEnumerable)root["Entries"]).Cast<object>().ToArray();
        Row[] rows = new Row[rawEntries.Length];
        Dictionary<string, Row> byId = new Dictionary<string, Row>(rawEntries.Length, StringComparer.Ordinal);
        int badId = 0, dupId = 0, badHash = 0, memberNoParent = 0, parentBad = 0, topParentBad = 0, layerBad = 0, depthBad = 0;
        int dupOrderFail = 0, dupLinkFail = 0;
        int unknown = 0, refused = 0, both = 0, unknownNonGap = 0;
        int romRows = 0, memberRows = 0, regionRows = 0, gapRows = 0;
        long maxDepth = 0;
        var layerCount = new Dictionary<string, int>(StringComparer.Ordinal);
        var unknownByLayer = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var unknownByCategory = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var refusedByFormat = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var hashes = new HashSet<string>(StringComparer.Ordinal);
        var firstByHash = new Dictionary<string, string>(StringComparer.Ordinal);
        var occurrences = new Dictionary<string, int>(StringComparer.Ordinal);
        var childActual = new Dictionary<string, int>(StringComparer.Ordinal);
        var containerKinds = new SortedDictionary<string, int>(StringComparer.Ordinal);
        int duplicateRows = 0, duplicatesAfterFirst = 0, duplicateGroups = 0;
        int discovered = 0, opened = 0, openedWithChildren = 0, refusedContainers = 0, pdr = 0;
        var containerFormats = new HashSet<string>(new string[] { "NARC", "GPC1", "GPC2", "PAC", "CountOffset" });

        for (int i = 0; i < rows.Length; i++)
        {
            Dictionary<string, object> e = D(rawEntries[i]);
            Row r = new Row();
            r.Id = Str(e, "ResourceId");
            r.Layer = Str(e, "Layer");
            r.Parent = Str(e, "ParentResourceId");
            r.Format = Str(e, "DetectedFormat");
            r.Parsing = Str(e, "ParsingStatus");
            r.Ident = Str(e, "IdentificationStatus");
            r.Category = Str(e, "ResourceCategory");
            r.Sha = Str(e, "SHA256");
            r.Dup = Str(e, "DuplicateOf");
            r.WsPath = Str(e, "WorkspacePath");
            r.Path = Str(e, "OriginalPath");
            r.Availability = Str(e, "ExtractionAvailability");
            r.Off = Num(e, "Offset");
            r.Cs = Num(e, "CompressedSize");
            r.Size = Num(e, "Size");
            r.Ds = Num(e, "DecompressedSize");
            r.Children = Num(e, "ChildCount");
            r.Depth = Num(e, "Depth");
            rows[i] = r;

            if (r.Id.Length == 0) badId++;
            if (byId.ContainsKey(r.Id)) dupId++; else byId[r.Id] = r;
            if (!IsLowerHash(r.Sha)) badHash++;
            hashes.Add(r.Sha);
            int occ;
            occurrences.TryGetValue(r.Sha, out occ);
            occurrences[r.Sha] = occ + 1;
            if (r.Dup.Length == 0)
            {
                if (firstByHash.ContainsKey(r.Sha)) dupOrderFail++; else firstByHash[r.Sha] = r.Id;
            }
            else
            {
                duplicateRows++;
                string first;
                if (!firstByHash.TryGetValue(r.Sha, out first) || first != r.Dup) dupLinkFail++;
            }
            int layerCountValue;
            layerCount.TryGetValue(r.Layer, out layerCountValue);
            layerCount[r.Layer] = layerCountValue + 1;
            if (r.Layer == "rom") romRows++;
            else if (r.Layer == "member") memberRows++;
            else if (r.Layer == "region") regionRows++;
            else if (r.Layer == "gap") gapRows++;
            else layerBad++;
            if (r.Depth > maxDepth) maxDepth = r.Depth;
            bool unk = r.Ident == "unknown";
            bool refu = r.Parsing == "refused";
            if (unk)
            {
                unknown++;
                if (r.Layer != "gap") unknownNonGap++;
                int n;
                unknownByLayer.TryGetValue(r.Layer, out n); unknownByLayer[r.Layer] = n + 1;
                unknownByCategory.TryGetValue(r.Category, out n); unknownByCategory[r.Category] = n + 1;
            }
            if (refu)
            {
                refused++;
                int n;
                refusedByFormat.TryGetValue(r.Format, out n); refusedByFormat[r.Format] = n + 1;
            }
            if (unk && refu) both++;

            if (r.Layer == "member")
            {
                Row parent;
                if (r.Parent.Length == 0) memberNoParent++;
                else if (!byId.ContainsKey(r.Parent) || !byId.TryGetValue(r.Parent, out parent)) parentBad++;
                else if (parent.Children <= 0 || parent.Parsing != "parsed") parentBad++;
                else if (r.Depth != parent.Depth + 1) depthBad++;
                if (r.Parent.Length > 0)
                {
                    int n; childActual.TryGetValue(r.Parent, out n); childActual[r.Parent] = n + 1;
                }
            }
            else if (r.Layer == "rom" || r.Layer == "region" || r.Layer == "gap")
            {
                if (r.Parent.Length != 0) topParentBad++;
            }

            if (containerFormats.Contains(r.Format))
            {
                discovered++;
                int n; containerKinds.TryGetValue(r.Format, out n); containerKinds[r.Format] = n + 1;
                if (r.Parsing == "parsed") { opened++; if (r.Children > 0) openedWithChildren++; }
                else if (r.Parsing == "refused") { refusedContainers++; if (r.Children == 0) pdr++; }
                else { if (r.Children == 0) pdr++; }
            }
            if (refu && r.Children == 0 && containerFormats.Contains(r.Format)) pdr++;
        }

        foreach (KeyValuePair<string, int> pair in occurrences)
        {
            if (pair.Value >= 2) { duplicateGroups++; duplicatesAfterFirst += pair.Value - 1; }
        }

        int childCountMismatch = 0;
        foreach (Row r in rows)
        {
            int actual;
            childActual.TryGetValue(r.Id, out actual);
            if (r.Children != actual) childCountMismatch++;
        }

        long childSum = 0;
        foreach (KeyValuePair<string, int> pair in childActual) childSum += pair.Value;

        a.Check(badId == 0 && dupId == 0, "Every entry has a unique non-empty ResourceId", "bad=" + badId + " dup=" + dupId);
        a.Check(badHash == 0, "Every entry has a lowercase 64-hex SHA-256", "bad=" + badHash);
        a.Check(layerBad == 0, "Every entry has a contract layer (rom, member, region, gap)", "bad=" + layerBad);
        a.Check(childCountMismatch == 0, "Every ChildCount equals its actual child rows", "mismatch=" + childCountMismatch);
        a.Check(childSum == memberRows, "Every member row is counted under one parent", "members=" + memberRows);

        int te = rows.Length;
        int uch = hashes.Count;
        int doValue = te - uch;
        long teFromLayers = (long)romRows + memberRows + regionRows + gapRows;

        a.Check(te == 104031 && te == teFromLayers, "TE equals Count(Entries) and the layer sum", "TE=" + te + " layers=" + teFromLayers);
        a.Check(romRows == 7516 && memberRows == 89044 && regionRows == 8 && gapRows == 7463, "Canonical layer counts", romRows + "/" + memberRows + "/" + regionRows + "/" + gapRows);
        a.Check(memberRows == childSum && memberRows == Num(Sub(s, "Layers"), "ArchiveMembers"), "NAO equals Layers.ArchiveMembers and member rows", "NAO=" + memberRows);
        a.Check(Num(Sub(s, "Layers"), "RomFiles") == romRows && Num(Sub(s, "Layers"), "NonFatRegions") == regionRows && Num(Sub(s, "Layers"), "Gaps") == gapRows && Num(s, "TotalEntries") == te, "Summary layers and TotalEntries match the entries", "");
        a.Check(uch == 55471 && Num(s, "UniqueContents") == uch, "UCH equals distinct SHA-256 values", "UCH=" + uch);
        a.Check(doValue == 48560 && duplicatesAfterFirst == doValue && Num(s, "DuplicateOccurrences") == doValue && duplicateRows == doValue, "DO equals TE - UCH and duplicate rows", "DO=" + doValue + " rows=" + duplicateRows + " calc=" + duplicatesAfterFirst);
        a.Check(duplicateGroups == 7499 && Num(s, "DuplicateGroups") == duplicateGroups, "Duplicate groups equal the summary", "groups=" + duplicateGroups);
        a.Check(dupOrderFail == 0 && dupLinkFail == 0, "DuplicateOf links point at the first occurrence", "order=" + dupOrderFail + " link=" + dupLinkFail);
        a.Check(unknown == 8574 && Num(s, "UnknownEntries") == unknown, "UR equals unknown rows and the summary", "UR=" + unknown);
        a.Check(unknownByLayer["gap"] == 7463 && unknownNonGap == 1111, "Unknown split: gaps and non-gap unknown rows", "gap=" + unknownByLayer["gap"] + " nongap=" + unknownNonGap);
        a.Check(unknownByCategory["unreferenced"] == 7463 && unknownByCategory["unknown"] == 1111, "Unknown split by category", "");
        a.Check(refused == 309 && Num(s, "RefusedEntries") == refused, "RR equals refused rows and the summary", "RR=" + refused);
        a.Check(refusedByFormat["BMED"] == 12 && refusedByFormat["BMMP"] == 283 && refusedByFormat["DAT"] == 13 && refusedByFormat["SADL"] == 1, "Refused rows are the four non-container formats", "");
        a.Check(both == 0, "No row is both unknown and refused on this inventory", "both=" + both);
        a.Check(pdr == 0 && refusedContainers == 0, "PDR is zero: no refused or partially discovered container", "pdr=" + pdr + " refusedContainers=" + refusedContainers);
        Dictionary<string, object> containers = Sub(s, "Containers");
        a.Check(discovered == 8193 && opened == 8193 && refusedContainers == 0, "Containers discovered/opened/refused", discovered + "/" + opened + "/" + refusedContainers);
        a.Check(openedWithChildren == 8191, "Opened containers with at least one child row", openedWithChildren.ToString());
        a.Check(Num(containers, "Discovered") == discovered && Num(containers, "Opened") == opened && Num(containers, "Refused") == refusedContainers, "Container counts equal the summary", "");
        a.Check(Num(containers, "MaxDepth") == maxDepth && maxDepth == 3, "Maximum depth is 3 and matches the summary", "max=" + maxDepth);
        Dictionary<string, object> kinds = Sub(containers, "Kinds");
        a.Check(containerKinds["CountOffset"] == 5 && containerKinds["GPC1"] == 2 && containerKinds["GPC2"] == 1671 && containerKinds["NARC"] == 6049 && containerKinds["PAC"] == 466, "Container kinds match the canonical set", "");
        bool kindsOk = kinds.Count == containerKinds.Count;
        foreach (KeyValuePair<string, int> pair in containerKinds) if (Num(kinds, pair.Key) != pair.Value) kindsOk = false;
        a.Check(kindsOk, "Summary container kinds equal the entries", "");

        int tdataRows = 0, tdataChildren = 0;
        for (int i = 0; i < 5; i++)
        {
            string id = "fat:7514!" + i;
            Row parent;
            if (!byId.TryGetValue(id, out parent)) continue;
            if (parent.Format != "CountOffset" || parent.Parsing != "parsed" || parent.Children != 17) continue;
            tdataRows++;
            int count = 0;
            bool idsOk = true;
            for (int c = 0; c < 17; c++)
            {
                Row child;
                string childId = id + "!" + c;
                if (!byId.TryGetValue(childId, out child) || child.Parent != id) { idsOk = false; break; }
                count++;
            }
            if (idsOk && count == 17) tdataChildren += count;
        }
        a.Check(tdataRows == 5 && tdataChildren == 85, "Five tdata CountOffset containers are parsed with 17 children each (85 rows)", "rows=" + tdataRows + " children=" + tdataChildren);

        // Structural VSL and full reslice.
        int structuralPass = 0, reslicePass = 0, cycleFail = 0, depthLimitFail = 0, rangeFail = 0;
        int topCsNeSize = 0;
        var resliceErrors = new List<string>();
        Reslicer reslicer = new Reslicer(rom);
        for (int i = 0; i < rows.Length; i++)
        {
            Row r = rows[i];
            bool ok = true;
            if (r.Off < 0 || r.Cs < 0 || r.Size < 0) { ok = false; rangeFail++; }
            if (r.Layer == "member")
            {
                Row parent;
                if (!byId.TryGetValue(r.Parent, out parent)) { ok = false; }
                else
                {
                    long sourceLength = parent.Ds >= 0 ? parent.Ds : parent.Size;
                    if (r.Off < 0 || r.Cs < 0 || r.Off + r.Cs > sourceLength) { ok = false; rangeFail++; }
                    int steps = 0;
                    Row walk = r;
                    bool cycle = false;
                    HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
                    while (walk.Layer == "member")
                    {
                        if (!seen.Add(walk.Id)) { cycle = true; break; }
                        Row up;
                        if (!byId.TryGetValue(walk.Parent, out up)) { cycle = true; break; }
                        walk = up;
                        steps++;
                        if (steps > 64) { cycle = true; break; }
                    }
                    if (cycle) { ok = false; cycleFail++; }
                    if (steps != r.Depth) { ok = false; }
                    if (r.Depth > 16) { ok = false; depthLimitFail++; }
                }
            }
            else
            {
                if (r.Parent.Length != 0) { ok = false; }
                if (r.Off < 0 || r.Cs < 0 || r.Off + r.Cs > rom.Length) { ok = false; rangeFail++; }
                if (r.Cs != r.Size) topCsNeSize++;
            }
            if (ok) structuralPass++;
            try
            {
                byte[] bytes = reslicer.BytesOf(r, byId);
                if (bytes.Length != r.Size) throw new InvalidDataException("length " + bytes.Length + " != Size " + r.Size);
                string hash = Sha256(bytes);
                if (hash != r.Sha)
                {
                    if (resliceErrors.Count < 30) resliceErrors.Add(r.Id + " hash " + hash + " != " + r.Sha);
                }
                else reslicePass++;
            }
            catch (Exception error)
            {
                if (resliceErrors.Count < 30) resliceErrors.Add(r.Id + " error " + error.Message);
            }
        }
        a.Check(structuralPass == te, "VSL structural checks pass for every entry", (te - structuralPass) + " failed; range=" + rangeFail + " cycle=" + cycleFail + " depth=" + depthLimitFail);
        a.Check(topCsNeSize == 0, "Top-level CompressedSize equals Size for every rom/region/gap row", "mismatch=" + topCsNeSize);
        a.Check(reslicePass == te, "VSL full reslice hash matches for every entry", (te - reslicePass) + " failed; " + String.Join("; ", resliceErrors.ToArray()));

        // Byte partition and unexplored regions, recomputed from the rows.
        long fatBytes = 0, regionBytes = 0, gapBytes = 0;
        List<long[]> spans = new List<long[]>();
        List<long[]> gapSpans = new List<long[]>();
        foreach (Row r in rows)
        {
            if (r.Layer == "rom")
            {
                fatBytes += r.Size;
                spans.Add(new long[] { r.Off, r.Off + r.Size });
            }
            else if (r.Layer == "region")
            {
                regionBytes += r.Size;
                spans.Add(new long[] { r.Off, r.Off + r.Size });
            }
            else if (r.Layer == "gap")
            {
                gapBytes += r.Size;
                gapSpans.Add(new long[] { r.Off, r.Off + r.Size });
            }
        }
        spans.Sort(delegate(long[] x, long[] y) { int d = x[0].CompareTo(y[0]); return d != 0 ? d : x[1].CompareTo(y[1]); });
        gapSpans.Sort(delegate(long[] x, long[] y) { return x[0].CompareTo(y[0]); });
        long overlapBytes = 0, coveredBytes = 0, previousEnd = 0;
        var expectedGaps = new List<long[]>();
        foreach (long[] span in spans)
        {
            if (span[0] > previousEnd) expectedGaps.Add(new long[] { previousEnd, span[0] });
            if (span[0] < previousEnd) overlapBytes += Math.Min(previousEnd, span[1]) - span[0];
            if (span[1] > previousEnd) previousEnd = span[1];
        }
        // Unique coverage from the sorted spans.
        coveredBytes = 0; long last = 0;
        foreach (long[] span in spans)
        {
            long start = Math.Max(span[0], last);
            if (span[1] > start) { coveredBytes += span[1] - start; last = span[1]; }
        }
        if (previousEnd < rom.Length) expectedGaps.Add(new long[] { previousEnd, rom.Length });
        long unexplored = rom.Length - coveredBytes - gapBytes;
        bool gapsMatch = expectedGaps.Count == gapSpans.Count;
        if (gapsMatch)
        {
            for (int i = 0; i < expectedGaps.Count; i++)
                if (expectedGaps[i][0] != gapSpans[i][0] || (expectedGaps[i][1] - expectedGaps[i][0]) != (gapSpans[i][1] - gapSpans[i][0])) gapsMatch = false;
        }
        Dictionary<string, object> part = Sub(s, "BytePartition");
        a.Check(Num(part, "RomBytes") == rom.Length, "Byte partition RomBytes equals the ROM size", "");
        a.Check(overlapBytes == 0 && Num(part, "OverlapBytes") == 0, "Byte partition has no overlap", "recomputed=" + overlapBytes);
        a.Check(fatBytes == Num(part, "FatEntryBytes") && regionBytes == Num(part, "RegionBytes") && gapBytes == Num(part, "GapBytes"), "Byte partition parts equal the row sums", "fat=" + fatBytes + " region=" + regionBytes + " gap=" + gapBytes);
        a.Check(coveredBytes == Num(part, "CoveredBytes") && coveredBytes + gapBytes == rom.Length && unexplored == 0, "Covered plus gap equals ROM bytes and unexplored bytes are zero", "covered=" + coveredBytes + " gap=" + gapBytes + " unexplored=" + unexplored);
        a.Check(Flag(part, "Matches"), "Summary BytePartition.Matches is true", "");
        a.Check(gapsMatch, "Gap rows equal the exact uncovered ROM intervals", "expected=" + expectedGaps.Count + " rows=" + gapSpans.Count);

        // Extraction availability and optional workspace file verification.
        Dictionary<string, object> extraction = Sub(s, "Extraction");
        int wsRows = 0, onDemandRows = 0, mismatchRows = 0, unavailableRows = 0, emptyWsBad = 0;
        long wsTotalBytes = 0;
        HashSet<string> wsDistinct = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!String.IsNullOrEmpty(workspace))
        {
            Dictionary<string, object> wc = Sub(s, "WorkspaceCheck");
            a.Check(Flag(wc, "Checked"), "Summary WorkspaceCheck is checked", "");
            int wsMatched = 0, wsBadHash = 0, wsMissing = 0, wsLengthBad = 0, wsEscape = 0;
            string rootPrefix = Path.GetFullPath(workspace).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            foreach (Row r in rows)
            {
                if (r.Availability == "workspace")
                {
                    wsRows++;
                    if (r.WsPath.Length == 0) { emptyWsBad++; continue; }
                    if (!wsDistinct.Add(r.WsPath)) wsEscape++;
                    string full = Path.GetFullPath(Path.Combine(workspace, r.WsPath.Replace('/', Path.DirectorySeparatorChar)));
                    if (!full.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase)) { wsEscape++; continue; }
                    if (!File.Exists(full)) { wsMissing++; continue; }
                    long length = new FileInfo(full).Length;
                    if (length != r.Size) { wsLengthBad++; continue; }
                    if (Sha256File(full) != r.Sha) { wsBadHash++; continue; }
                    wsMatched++;
                    wsTotalBytes += length;
                }
                else if (r.Availability == "on-demand") onDemandRows++;
                else if (r.Availability == "mismatch") mismatchRows++;
                else unavailableRows++;
                if (r.Availability != "workspace" && r.WsPath.Length != 0) emptyWsBad++;
            }
            a.Check(emptyWsBad == 0, "WorkspacePath is present only on workspace-available rows", "bad=" + emptyWsBad);
            a.Check(wsEscape == 0, "Every workspace row path stays inside the workspace and is distinct", "bad=" + wsEscape);
            a.Check(wsMissing == 0 && wsLengthBad == 0 && wsBadHash == 0, "Every workspace row file exists with matching length and SHA-256", "missing=" + wsMissing + " length=" + wsLengthBad + " hash=" + wsBadHash);
            a.Check(wsRows == 7521 && wsMatched == wsRows && Num(extraction, "Workspace") == wsRows, "Workspace rows equal the summary and all match", "rows=" + wsRows + " matched=" + wsMatched);
            a.Check(Num(wc, "FilesInWorkspaceUnpacked") == wsRows && Num(wc, "MappedFiles") == wsRows && Num(wc, "Matched") == wsRows && Num(wc, "MismatchedCount") == 0 && Num(wc, "MissingCount") == 0 && Num(wc, "UnmappedCount") == 0, "Summary WorkspaceCheck counts match the verified files", "");
        }
        else
        {
            foreach (Row r in rows)
            {
                if (r.Availability == "workspace") wsRows++;
                else if (r.Availability == "on-demand") onDemandRows++;
                else if (r.Availability == "mismatch") mismatchRows++;
                else unavailableRows++;
            }
        }
        a.Check(wsRows + onDemandRows + mismatchRows + unavailableRows == te, "Extraction availability counts cover every entry", "");
        a.Check(Num(extraction, "Workspace") == wsRows && Num(extraction, "OnDemand") == onDemandRows && Num(extraction, "Mismatch") == mismatchRows && Num(extraction, "Unavailable") == unavailableRows, "Summary extraction counts equal the entries", "");

        a.Notes.Add("TE=" + te + " layers=" + romRows + "/" + memberRows + "/" + regionRows + "/" + gapRows);
        a.Notes.Add("UCH=" + uch + " DO=" + doValue + " groups=" + duplicateGroups + " UR=" + unknown + " RR=" + refused + " PDR=" + pdr);
        a.Notes.Add("Containers=" + discovered + "/" + opened + "/" + refusedContainers + " withChildren=" + openedWithChildren + " kinds CountOffset=" + containerKinds["CountOffset"] + " GPC1=" + containerKinds["GPC1"] + " GPC2=" + containerKinds["GPC2"] + " NARC=" + containerKinds["NARC"] + " PAC=" + containerKinds["PAC"] + " maxDepth=" + maxDepth);
        a.Notes.Add("Tdata parsed=" + tdataRows + " children=" + tdataChildren);
        a.Notes.Add("VSL_structural=" + structuralPass + "/" + te + " VSL_reslice=" + reslicePass + "/" + te + " reslice_errors=" + resliceErrors.Count);
        a.Notes.Add("BytePartition rom=" + rom.Length + " fat=" + fatBytes + " region=" + regionBytes + " gap=" + gapBytes + " overlap=" + overlapBytes + " covered=" + coveredBytes + " unexplored=" + unexplored + " gapRowsExact=" + gapsMatch);
        if (!String.IsNullOrEmpty(workspace)) a.Notes.Add("Workspace rows=" + wsRows + " distinct=" + wsDistinct.Count + " verifiedFiles=" + wsRows + " bytes=" + wsTotalBytes);
        else a.Notes.Add("Workspace row files not checked (no -Workspace); summary workspace rows=" + wsRows);
        a.Notes.Add("inventory_sha256=" + invHash + " summary_sha256=" + sumHash + " rom_bytes=" + rom.Length + " elapsed_ms=" + watch.ElapsedMilliseconds);
        a.Notes.Add("CHECKS=" + a.Checks + " FAILED=" + a.Failed);

        StringBuilder text = new StringBuilder();
        foreach (string note in a.Notes) text.AppendLine(note);
        if (a.Failed > 0)
        {
            text.AppendLine("FAILURES:");
            foreach (string failure in a.Failures) text.AppendLine("  " + failure);
            throw new InvalidOperationException("FAIL: " + a.Failed + " of " + a.Checks + " checks failed." + Environment.NewLine + text.ToString());
        }
        return text.ToString();
    }
}
'@

$result = [QaUniversalInventoryRealAudit]::Run($RomPath, $Inventory, $Summary, $Workspace)
Write-Output $result.TrimEnd()
$checkLine = @($result -split "`r?`n" | Where-Object { $_ -like 'CHECKS=*' })[0]
if ($checkLine -notmatch '^CHECKS=(\d+) FAILED=(\d+)$') { throw 'Audit did not report a check count.' }
$checks = [int]$Matches[1]
$failed = [int]$Matches[2]
if ($failed -ne 0) { throw "FAIL: $failed audit checks failed." }
if (-not [string]::IsNullOrWhiteSpace($Receipt)) {
    $receiptDir = Split-Path -Parent ([IO.Path]::GetFullPath($Receipt))
    if ($receiptDir -and -not (Test-Path -LiteralPath $receiptDir)) { [IO.Directory]::CreateDirectory($receiptDir) | Out-Null }
    $lines = @($result -split "`r?`n")
    $map = @{}
    foreach ($line in $lines) { if ($line -match '^([A-Za-z_]+)=(.*)$') { $map[$Matches[1]] = $Matches[2] } }
    $record = [ordered]@{
        Kind = 'dqix-universal-inventory-real-audit'
        Date = (Get-Date).ToString('yyyy-MM-dd')
        RomPath = $RomPath
        RomBytes = (Get-Item -LiteralPath $RomPath).Length
        RomSHA256 = (Get-FileHash -LiteralPath $RomPath -Algorithm SHA256).Hash.ToLowerInvariant()
        InventoryPath = $Inventory
        InventorySHA256 = (Get-FileHash -LiteralPath $Inventory -Algorithm SHA256).Hash.ToLowerInvariant()
        SummaryPath = $Summary
        SummarySHA256 = (Get-FileHash -LiteralPath $Summary -Algorithm SHA256).Hash.ToLowerInvariant()
        Workspace = $Workspace
        Checks = $checks
        Failed = $failed
        Result = 'PASS'
        Notes = $lines
    }
    $json = $record | ConvertTo-Json -Depth 4
    [IO.File]::WriteAllText($Receipt, $json, (New-Object Text.UTF8Encoding($false)))
}
Write-Output ("PASS: {0} universal inventory real-checkpoint audit checks. VSL reslice {1}." -f $checks, (@($result -split "`r?`n" | Where-Object { $_ -like 'VSL_structural=*' })[0]))
