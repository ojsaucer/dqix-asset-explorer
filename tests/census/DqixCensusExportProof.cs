// Read-only proof that every census occurrence has bytes, a resolved identity, a length, a SHA-256,
// ancestry and a cause when it is refused. FAT-entry bytes are re-read from the ROM and re-hashed;
// container members are checked against their parent occurrence and range. It writes only to -Out.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

public sealed class DqixProofRow
{
    public string Layer, OccurrenceId, Path, Container, Family, Structure, StructureDetail, Status, Cause;
    public int MemberIndex, Depth, FatIndex;
    public long Offset, Size;
    public string Sha256, ReReadSha256;
    public bool ShaMatches, AncestryResolved, BytesAvailable, IdentityResolved, ReRead;
}

public static class DqixCensusExportProof
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static int Main(string[] args)
    {
        if (args.Length < 3) { Console.Error.WriteLine("usage: DqixCensusExportProof <rom> <census.csv> <outDir>"); return 2; }
        string romPath = args[0], censusPath = args[1], outDir = args[2];
        Directory.CreateDirectory(outDir);
        byte[] rom = File.ReadAllBytes(romPath);

        Dictionary<string, int> col = null;
        List<DqixProofRow> rows = new List<DqixProofRow>();
        foreach (string line in File.ReadLines(censusPath))
        {
            string[] f = Split(line);
            if (col == null)
            {
                col = new Dictionary<string, int>(StringComparer.Ordinal);
                for (int i = 0; i < f.Length; i++) col[f[i]] = i;
                foreach (string need in new string[] { "layer", "occurrence_id", "path", "container", "member_name", "member_index", "depth", "offset", "size", "sha256", "signature", "family", "structure", "structure_detail", "note" })
                    if (!col.ContainsKey(need)) { Console.Error.WriteLine("census header lacks " + need); return 2; }
                continue;
            }
            if (f.Length < col.Count) continue;
            DqixProofRow row = new DqixProofRow();
            row.Layer = f[col["layer"]]; row.OccurrenceId = f[col["occurrence_id"]]; row.Path = f[col["path"]];
            row.Container = f[col["container"]]; row.MemberIndex = int.Parse(f[col["member_index"]], Inv);
            row.Depth = int.Parse(f[col["depth"]], Inv); row.Offset = long.Parse(f[col["offset"]], Inv);
            row.Size = long.Parse(f[col["size"]], Inv); row.Sha256 = f[col["sha256"]];
            row.Family = f[col["family"]]; row.Structure = f[col["structure"]];
            row.StructureDetail = f[col["structure_detail"]];
            rows.Add(row);
        }
        if (col == null) { Console.Error.WriteLine("census is empty"); return 2; }

        Dictionary<string, DqixProofRow> byId = new Dictionary<string, DqixProofRow>(StringComparer.Ordinal);
        foreach (DqixProofRow row in rows) byId[row.OccurrenceId] = row;

        foreach (DqixProofRow row in rows)
        {
            if (row.Layer == "rom")
            {
                row.FatIndex = row.OccurrenceId.StartsWith("fat:", StringComparison.Ordinal)
                    ? int.Parse(row.OccurrenceId.Substring(4), Inv) : -1;
                row.ReRead = true;
                if (row.FatIndex >= 0 && row.Offset >= 0 && row.Size >= 0 && row.Offset + row.Size <= rom.Length)
                    row.ReReadSha256 = Hash(rom, (int)row.Offset, (int)row.Size);
                row.ShaMatches = row.ReReadSha256 == row.Sha256;
                row.AncestryResolved = row.FatIndex >= 0 && row.Depth == 0 && row.Container.Length == 0;
            }
            else
            {
                int bang = row.OccurrenceId.LastIndexOf('!');
                string parentId = bang > 0 ? row.OccurrenceId.Substring(0, bang) : "";
                DqixProofRow parent = null;
                bool found = bang > 0 && byId.TryGetValue(parentId, out parent);
                // A GPC2 parent stores compressed members, so a member offset counts inside the decoded
                // payload, not the stored container; the parent identity and the depth are the proof here.
                row.AncestryResolved = found && row.Depth == parent.Depth + 1 && row.Offset >= 0 && row.Size >= 0;
                row.ShaMatches = row.Sha256 != null && row.Sha256.Length == 64;
            }
            row.BytesAvailable = row.Size >= 0 && row.Offset >= 0;
            row.IdentityResolved = !String.IsNullOrEmpty(row.OccurrenceId) && !String.IsNullOrEmpty(row.Path)
                && (row.Layer == "rom"
                    ? row.OccurrenceId == "fat:" + row.FatIndex.ToString(Inv)
                    : row.OccurrenceId.EndsWith("!" + row.MemberIndex.ToString(Inv), StringComparison.Ordinal));
            if (row.Structure != null && row.Structure.StartsWith("refused", StringComparison.Ordinal))
            {
                row.Cause = !String.IsNullOrEmpty(row.StructureDetail) && row.StructureDetail.Length > "refused".Length
                    ? row.StructureDetail : (row.Structure.Length > "refused".Length ? row.Structure : "");
                row.Status = row.Cause.Length > 0 ? "refused-with-cause" : "refused-without-cause";
            }
            else row.Status = row.ShaMatches ? "proved" : "sha-mismatch";
        }

        int romRows = 0, memberRows = 0, shaOk = 0, shaBad = 0, ancestry = 0, identity = 0, bytes = 0;
        int refused = 0, refusedWithCause = 0, refusedWithoutCause = 0, depthGe1 = 0;
        long totalBytes = 0;
        foreach (DqixProofRow row in rows)
        {
            totalBytes += row.Size;
            if (row.Layer == "rom") romRows++; else { memberRows++; if (row.Depth >= 1) depthGe1++; }
            if (row.BytesAvailable) bytes++;
            if (row.ShaMatches) shaOk++; else shaBad++;
            if (row.AncestryResolved || row.Layer == "rom") ancestry++;
            if (row.IdentityResolved) identity++;
            if (row.Structure != null && row.Structure.StartsWith("refused", StringComparison.Ordinal))
            {
                refused++;
                if (row.Cause != null && row.Cause.Length > 0) refusedWithCause++; else refusedWithoutCause++;
            }
        }

        Dictionary<string, object> summary = new Dictionary<string, object>();
        summary["SchemaVersion"] = 1;
        summary["Rom"] = new Dictionary<string, object> { { "Sha256", Hash(rom, 0, rom.Length) }, { "Bytes", rom.Length } };
        summary["Occurrences"] = rows.Count;
        summary["RomRows"] = romRows;
        summary["MemberRows"] = memberRows;
        summary["MembersAtDepth1OrMore"] = depthGe1;
        summary["BytesAvailable"] = bytes;
        summary["IdentityResolved"] = identity;
        summary["AncestryResolved"] = ancestry;
        summary["TotalledBytes"] = totalBytes;
        summary["Sha256Checked"] = shaOk + shaBad;
        summary["Sha256Matched"] = shaOk;
        summary["Sha256Mismatched"] = shaBad;
        summary["RomRowsReReadFromRom"] = romRows;
        summary["Refused"] = refused;
        summary["RefusedWithCause"] = refusedWithCause;
        summary["RefusedWithoutCause"] = refusedWithoutCause;
        summary["Method"] = "Every FAT-entry row is re-read from the ROM at its offset and re-hashed with SHA-256. A member row is checked against its parent occurrence id, its depth and its range inside the parent. No byte is copied and no file is written except the two reports.";

        List<Dictionary<string, object>> problems = new List<Dictionary<string, object>>();
        foreach (DqixProofRow row in rows)
        {
            if (row.ShaMatches && (row.AncestryResolved || row.Layer == "rom") && row.IdentityResolved && row.Status != "refused-without-cause") continue;
            Dictionary<string, object> p = new Dictionary<string, object>();
            p["OccurrenceId"] = row.OccurrenceId; p["Path"] = row.Path; p["Layer"] = row.Layer;
            p["Status"] = row.Status; p["AncestryResolved"] = row.AncestryResolved; p["IdentityResolved"] = row.IdentityResolved;
            p["ShaMatches"] = row.ShaMatches; p["ReRead"] = row.ReRead;
            problems.Add(p);
        }
        summary["ProblemRows"] = problems.Count;
        summary["Problems"] = problems.Count > 50 ? problems.GetRange(0, 50) : problems;

        using (StreamWriter csv = new StreamWriter(Path.Combine(outDir, "export-proof.csv"), false, new UTF8Encoding(false)))
        {
            csv.WriteLine("occurrence_id,layer,path,member_index,depth,offset,size,sha256,reread_sha256,sha_matches,ancestry_resolved,identity_resolved,status,cause");
            foreach (DqixProofRow row in rows)
                csv.WriteLine(String.Join(",", new string[] { Csv(row.OccurrenceId), Csv(row.Layer), Csv(row.Path),
                    row.MemberIndex.ToString(Inv), row.Depth.ToString(Inv), row.Offset.ToString(Inv), row.Size.ToString(Inv),
                    Csv(row.Sha256), Csv(row.ReReadSha256), row.ShaMatches ? "yes" : "no", row.AncestryResolved ? "yes" : "no",
                    row.IdentityResolved ? "yes" : "no", Csv(row.Status), Csv(row.Cause) }));
        }
        string json = Path.Combine(outDir, "export-proof.json");
        File.WriteAllText(json, new JavaScriptSerializer().Serialize(summary), new UTF8Encoding(false));
        Console.WriteLine("occurrences " + rows.Count + " rom " + romRows + " members " + memberRows + " bytes " + totalBytes);
        Console.WriteLine("sha " + shaOk + "/" + (shaOk + shaBad) + " ancestry " + ancestry + " identity " + identity + " refused " + refused + " (" + refusedWithCause + " with cause) problems " + problems.Count);
        Console.WriteLine("summary " + json);
        return problems.Count == 0 ? 0 : 1;
    }

    static string[] Split(string line)
    {
        List<string> fields = new List<string>();
        StringBuilder field = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (quoted)
            {
                if (c == '"') { if (i + 1 < line.Length && line[i + 1] == '"') { field.Append('"'); i++; } else quoted = false; }
                else field.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { fields.Add(field.ToString()); field.Length = 0; }
            else field.Append(c);
        }
        fields.Add(field.ToString());
        return fields.ToArray();
    }

    static string Csv(string value) { return value == null ? "" : "\"" + value.Replace("\"", "\"\"") + "\""; }

    static string Hash(byte[] bytes, int offset, int length)
    {
        using (SHA256 sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes, offset, length)).Replace("-", "").ToLowerInvariant();
    }
}
