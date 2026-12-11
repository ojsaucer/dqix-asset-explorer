// Read-only reader for the 13 param blocks in data/data/tmap/param.pac (p_500..p_514.dat).
// It proves only what the bytes show: a 24-byte record grid whose +4 word is 0xFF in every record,
// and a trailing region after the last record. No field is named, because no source describes these
// blocks and the values carry no self-describing header.
// It never writes to the ROM or a prepared workspace; it writes to its output folder only.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

public sealed class DqixParamRecord
{
    public string File;
    public int Index, Offset;
    public uint Raw_0x00, Raw_0x04, Raw_0x0F, Raw_0x13;
    public ushort Raw_0x08, Raw_0x0A, Raw_0x0C;
    public byte Raw_0x0E, Raw_0x17;
    public string Hex;
}

public sealed class DqixParamFile
{
    public string Name;
    public int Length, Records, FirstRecordOffset, LastRecordEnd, TailOffset, TailLength;
    public bool MarkerEveryRecord, StrideIs24;
    public string TailHex = "";
    public List<DqixParamRecord> List = new List<DqixParamRecord>();
}

public static class DqixParamLayouts
{
    public const int Stride = 24;
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

    // The record marker: the word at +4 is 0xFF in every record of every block.
    public static bool IsRecordStart(byte[] bytes, int at)
    {
        return at + 8 <= bytes.Length && bytes[at + 4] == 0xFF && bytes[at + 5] == 0 && bytes[at + 6] == 0 && bytes[at + 7] == 0;
    }

    public static DqixParamFile Read(string name, byte[] bytes)
    {
        DqixParamFile file = new DqixParamFile();
        file.Name = name; file.Length = bytes.Length;
        List<int> starts = new List<int>();
        for (int at = 0; at + Stride <= bytes.Length; at++) if (IsRecordStart(bytes, at)) starts.Add(at);
        file.Records = starts.Count;
        if (starts.Count == 0) return file;
        file.FirstRecordOffset = starts[0];
        file.LastRecordEnd = starts[starts.Count - 1] + Stride;
        file.MarkerEveryRecord = true;
        file.StrideIs24 = true;
        for (int i = 0; i < starts.Count; i++)
        {
            if (!IsRecordStart(bytes, starts[i])) file.MarkerEveryRecord = false;
            if (i > 0 && starts[i] - starts[i - 1] != Stride) file.StrideIs24 = false;
        }
        file.TailOffset = file.LastRecordEnd;
        file.TailLength = bytes.Length - file.LastRecordEnd;
        if (file.TailLength > 0)
        {
            StringBuilder hex = new StringBuilder();
            for (int i = file.LastRecordEnd; i < bytes.Length; i++) hex.Append(bytes[i].ToString("x2", Inv));
            file.TailHex = hex.ToString();
        }
        foreach (int at in starts)
        {
            DqixParamRecord r = new DqixParamRecord();
            r.File = name; r.Index = file.List.Count; r.Offset = at;
            r.Raw_0x00 = BitConverter.ToUInt32(bytes, at);
            r.Raw_0x04 = BitConverter.ToUInt32(bytes, at + 4);
            r.Raw_0x08 = BitConverter.ToUInt16(bytes, at + 8);
            r.Raw_0x0A = BitConverter.ToUInt16(bytes, at + 10);
            r.Raw_0x0C = BitConverter.ToUInt16(bytes, at + 12);
            r.Raw_0x0E = bytes[at + 14];
            r.Raw_0x0F = BitConverter.ToUInt32(bytes, at + 15);
            r.Raw_0x13 = BitConverter.ToUInt32(bytes, at + 19);
            r.Raw_0x17 = bytes[at + 23];
            StringBuilder hex = new StringBuilder();
            for (int i = 0; i < Stride; i++) hex.Append(bytes[at + i].ToString("x2", Inv));
            r.Hex = hex.ToString();
            file.List.Add(r);
        }
        return file;
    }

    public static string Run(string folder, string outDir)
    {
        if (!Directory.Exists(folder)) throw new DirectoryNotFoundException("No such folder: " + folder);
        Directory.CreateDirectory(outDir);
        string[] paths = Directory.GetFiles(folder, "p_*.dat");
        Array.Sort(paths, StringComparer.Ordinal);
        if (paths.Length == 0) throw new InvalidDataException("No p_*.dat files in " + folder);

        List<DqixParamFile> files = new List<DqixParamFile>();
        List<DqixParamRecord> records = new List<DqixParamRecord>();
        foreach (string path in paths)
        {
            DqixParamFile f = Read(Path.GetFileName(path), File.ReadAllBytes(path));
            files.Add(f);
            records.AddRange(f.List);
        }

        StringBuilder csv = new StringBuilder();
        csv.AppendLine("param_file,record_index,offset,raw_0x00,raw_0x04,raw_0x08,raw_0x0A,raw_0x0C,raw_0x0E,raw_0x0F,raw_0x13,raw_0x17,record_hex");
        foreach (DqixParamRecord r in records)
        {
            csv.Append(r.File).Append(',').Append(r.Index.ToString(Inv)).Append(',').Append(r.Offset.ToString(Inv)).Append(',')
                .Append(r.Raw_0x00.ToString(Inv)).Append(',').Append(r.Raw_0x04.ToString(Inv)).Append(',')
                .Append(r.Raw_0x08.ToString(Inv)).Append(',').Append(r.Raw_0x0A.ToString(Inv)).Append(',')
                .Append(r.Raw_0x0C.ToString(Inv)).Append(',').Append(r.Raw_0x0E.ToString(Inv)).Append(',')
                .Append(r.Raw_0x0F.ToString(Inv)).Append(',').Append(r.Raw_0x13.ToString(Inv)).Append(',')
                .Append(r.Raw_0x17.ToString(Inv)).Append(',').Append(r.Hex).AppendLine();
        }
        string csvPath = Path.Combine(outDir, "param-records.csv");
        File.WriteAllText(csvPath, csv.ToString(), new UTF8Encoding(false));

        bool marker = true, stride = true, sameTail = true;
        int firstTail = files[0].TailLength;
        foreach (DqixParamFile f in files)
        {
            if (!f.MarkerEveryRecord) marker = false;
            if (!f.StrideIs24) stride = false;
            if (f.TailLength != firstTail) sameTail = false;
        }

        Dictionary<string, object> summary = new Dictionary<string, object>();
        summary["SchemaVersion"] = 1;
        summary["Method"] = "24-byte record grid found by the 0xFF word at +4; fields are reported by offset only. No field is named.";
        summary["Source"] = "data/data/tmap/param.pac members p_500..p_514.dat";
        summary["Files"] = files.Count;
        summary["Records"] = records.Count;
        summary["Stride"] = Stride;
        summary["MarkerWordAtPlus4Is0xFF"] = marker;
        summary["GapsAll24"] = stride;
        summary["TailLengthSameInEveryFile"] = sameTail;
        List<Dictionary<string, object>> fileRows = new List<Dictionary<string, object>>();
        foreach (DqixParamFile f in files)
        {
            Dictionary<string, object> row = new Dictionary<string, object>();
            row["Name"] = f.Name; row["Length"] = f.Length; row["Records"] = f.Records;
            row["FirstRecordOffset"] = f.FirstRecordOffset; row["TailOffset"] = f.TailOffset;
            row["TailLength"] = f.TailLength; row["TailHex"] = f.TailHex;
            fileRows.Add(row);
        }
        summary["FileRows"] = fileRows;

        // Ranges of each raw field, so a reader can see what the values do without naming them.
        Dictionary<string, object> ranges = new Dictionary<string, object>();
        ranges["raw_0x00"] = Range(records.ConvertAll(r => (double)r.Raw_0x00));
        ranges["raw_0x08"] = Range(records.ConvertAll(r => (double)r.Raw_0x08));
        ranges["raw_0x0A"] = Range(records.ConvertAll(r => (double)r.Raw_0x0A));
        ranges["raw_0x0C"] = Range(records.ConvertAll(r => (double)r.Raw_0x0C));
        ranges["raw_0x0E"] = Range(records.ConvertAll(r => (double)r.Raw_0x0E));
        ranges["raw_0x0F"] = Range(records.ConvertAll(r => (double)r.Raw_0x0F));
        ranges["raw_0x13"] = Range(records.ConvertAll(r => (double)r.Raw_0x13));
        ranges["raw_0x17"] = Range(records.ConvertAll(r => (double)r.Raw_0x17));
        summary["Ranges"] = ranges;

        string summaryPath = Path.Combine(outDir, "param-summary.json");
        File.WriteAllText(summaryPath, Json.Serialize(summary), new UTF8Encoding(false));
        return summaryPath;
    }

    static Dictionary<string, object> Range(List<double> values)
    {
        Dictionary<string, object> range = new Dictionary<string, object>();
        if (values.Count == 0) { range["Min"] = 0; range["Max"] = 0; return range; }
        double min = values[0], max = values[0];
        foreach (double v in values) { if (v < min) min = v; if (v > max) max = v; }
        range["Min"] = min; range["Max"] = max;
        return range;
    }
}
