// Read-only sound-effect audit. It uses the application's own readers and renderer
// (DqixSdat, DqixSseqArchive, DqixSseq, DqixSequenceAudio, DqixMidiExport) and adds no audio stack.
// It never writes to the ROM or a prepared workspace; WAV and MIDI files go to the output folder only.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

public sealed class DqixSeRow
{
    public string Sdat;
    public string Family;
    public string Name;
    public int ArchiveIndex, RecordIndex, Bank;
    public bool Used, Duplicate;
    public string DuplicateOf = "";
    public int LengthMs, Notes, Voices, Unresolved, Unsupported, WavBytes, MidiBytes;
    public string Causes = "", Refusal = "", MidiRefusal = "";
    public long Ticks;
    public string SequenceHash = "";
}

public static class DqixSoundEffectAudit
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

    // Bind one SSAR archive's records without rendering. Used by the ROM-free suite.
    public static List<DqixSeRow> BindArchive(byte[] ssarBytes, string family, string source, int archiveIndex, int maxRecords)
    {
        List<DqixSeRow> rows = new List<DqixSeRow>();
        DqixSseqArchive archive = DqixSseqArchive.Parse(ssarBytes, source);
        for (int i = 0; i < archive.EntryList.Count && rows.Count < maxRecords; i++)
        {
            DqixSseqArchiveEntry entry = archive.EntryList[i];
            DqixSeRow row = new DqixSeRow();
            row.Sdat = source; row.Family = family;
            row.ArchiveIndex = archiveIndex; row.RecordIndex = i;
            row.Name = family + "/SEQARC" + archiveIndex.ToString(Inv) + "/SE" + i.ToString("D3", Inv);
            row.Used = entry.Used; row.Bank = entry.Bank;
            if (!entry.Used) { rows.Add(row); continue; }
            try
            {
                DqixSseq sseq = DqixSseq.ReadArchiveEntry(archive, i, source);
                row.Ticks = sseq.TickRange;
                row.Notes = sseq.NotesDecoded;
                row.SequenceHash = Hash(archive.EntryBytes(i));
            }
            catch (Exception error) { row.Refusal = Short(error); }
            rows.Add(row);
        }
        return rows;
    }

    public static string Run(string[] sdatPaths, string outDir, int renderBudget, int midiBudget, bool writeWav)
    {
        if (sdatPaths == null || sdatPaths.Length == 0) throw new ArgumentException("At least one SDAT path is required.");
        Directory.CreateDirectory(outDir);
        string wavDir = Path.Combine(outDir, "wav");
        string midiDir = Path.Combine(outDir, "midi");
        Directory.CreateDirectory(wavDir);
        Directory.CreateDirectory(midiDir);

        List<DqixSeRow> rows = new List<DqixSeRow>();
        List<string> archiveRefusals = new List<string>();
        int usedTotal = 0, holesTotal = 0, archivesTotal = 0, unusedRows = 0, usedArchives = 0;
        int rendered = 0, midiDone = 0;
        long wavBytes = 0, midiBytes = 0, durationMs = 0;
        int minBytes = Int32.MaxValue, maxBytes = 0;
        string minName = "", maxName = "";
        int sampleRate = 0;
        Dictionary<string, int> causes = new Dictionary<string, int>(StringComparer.Ordinal);
        Dictionary<string, int> duplicateHashes = new Dictionary<string, int>(StringComparer.Ordinal);
        Dictionary<string, string> firstByName = new Dictionary<string, string>(StringComparer.Ordinal);
        List<Dictionary<string, object>> overCeiling = new List<Dictionary<string, object>>();
        int duplicateOccurrences = 0;
        DateTime started = DateTime.UtcNow;

        foreach (string path in sdatPaths)
        {
            string family = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
            byte[] sdat = File.ReadAllBytes(path);
            DqixSdatArchive archive = DqixSdat.Read(sdat, path);
            int archives = archive.SequenceArchives;
            for (int a = 0; a < archives; a++)
            {
                archivesTotal++;
                DqixSseqArchive ssar;
                try { ssar = DqixSseqArchive.Read(sdat, a, path); }
                catch (Exception error)
                {
                    if (Short(error).IndexOf("unused list entry", StringComparison.Ordinal) >= 0) { unusedRows++; continue; } archiveRefusals.Add(family + "/SEQARC" + a.ToString(Inv) + ": " + Short(error));
                    continue;
                }
                usedArchives++; holesTotal += ssar.Holes;
                for (int i = 0; i < ssar.EntryList.Count; i++)
                {
                    DqixSseqArchiveEntry entry = ssar.EntryList[i];
                    if (!entry.Used) continue;
                    usedTotal++;
                    DqixSeRow row = new DqixSeRow();
                    row.Sdat = path; row.Family = family;
                    row.ArchiveIndex = a; row.RecordIndex = i; row.Used = true; row.Bank = entry.Bank;
                    row.Name = family + "/SEQARC" + a.ToString(Inv) + "/SE" + i.ToString("D3", Inv);
                    DqixSseq sseq = null;
                    try { sseq = DqixSseq.ReadArchiveEntry(ssar, i, path); }
                    catch (Exception error) { row.Refusal = Short(error); }
                    if (sseq != null)
                    {
                        row.Ticks = sseq.TickRange;
                        row.Notes = sseq.NotesDecoded;
                        row.SequenceHash = Hash(ssar.EntryBytes(i));
                        int seen;
                        if (duplicateHashes.TryGetValue(row.SequenceHash, out seen))
                        {
                            duplicateHashes[row.SequenceHash] = seen + 1;
                            duplicateOccurrences++;
                            row.Duplicate = true;
                            string first;
                            if (firstByName.TryGetValue(row.SequenceHash, out first)) row.DuplicateOf = first;
                        }
                        else
                        {
                            duplicateHashes[row.SequenceHash] = 1;
                            firstByName[row.SequenceHash] = row.Name;
                        }
                        if (String.IsNullOrEmpty(row.Refusal) && rendered < renderBudget)
                        {
                            try
                            {
                                DqixSequenceRenderResult result = DqixSequenceAudio.RenderFullWav(sdat, archive, sseq, entry.Bank);
                                if (result.Wav == null || result.Wav.Length == 0) throw new InvalidDataException("renderer returned no WAV bytes");
                                row.LengthMs = result.Milliseconds;
                                row.Voices = result.Voices;
                                row.Unresolved = result.UnresolvedNotes;
                                row.Unsupported = result.UnsupportedInstruments;
                                row.Causes = result.CauseSummary();
                                row.WavBytes = result.Wav.Length;
                                sampleRate = result.SampleRate;
                                string name = row.Name.Replace('/', '_');
                                if (writeWav) File.WriteAllBytes(Path.Combine(wavDir, name + ".wav"), result.Wav);
                                rendered++;
                                wavBytes += result.Wav.Length;
                                durationMs += result.Milliseconds;
                                if (result.Wav.Length < minBytes) { minBytes = result.Wav.Length; minName = row.Name; }
                                if (result.Wav.Length > maxBytes) { maxBytes = result.Wav.Length; maxName = row.Name; }
                                if (row.Unresolved > 0)
                                {
                                    int count;
                                    causes.TryGetValue(row.Causes, out count);
                                    causes[row.Causes] = count + row.Unresolved;
                                }
                            }
                            catch (Exception error) { row.Refusal = Short(error); }
                        }
                        if (!String.IsNullOrEmpty(row.Refusal) && row.Refusal.IndexOf("export ceiling", StringComparison.Ordinal) >= 0) { int runs = row.Refusal.IndexOf("runs ", StringComparison.Ordinal); int ends = row.Refusal.IndexOf(" ms", StringComparison.Ordinal); int ms; if (runs > 0 && ends > runs && Int32.TryParse(row.Refusal.Substring(runs + 5, ends - runs - 5), NumberStyles.Integer, Inv, out ms)) row.LengthMs = ms; }
                        if ((String.IsNullOrEmpty(row.Refusal) || row.Refusal.IndexOf("export ceiling", StringComparison.Ordinal) >= 0) && row.LengthMs > DqixSequenceAudio.MaxExportMilliseconds)
                        {
                            Dictionary<string, object> over = new Dictionary<string, object>();
                            over["Name"] = row.Name; over["Milliseconds"] = row.LengthMs; over["Reason"] = row.Refusal;
                            overCeiling.Add(over);
                        }
                        if (String.IsNullOrEmpty(row.Refusal) && midiDone < midiBudget)
                        {
                            try
                            {
                                DqixMidiExport.Result midi = DqixMidiExport.Export(sseq, Path.Combine(midiDir, row.Name.Replace('/', '_') + ".mid"));
                                row.MidiBytes = (int)midi.Bytes;
                                midiBytes += midi.Bytes;
                                midiDone++;
                            }
                            catch (Exception error) { row.MidiRefusal = Short(error); }
                        }
                    }
                    rows.Add(row);
                }
            }
        }

        // The music comparison runs through the same renderer: bgm sequence 1, the path proved earlier.
        Dictionary<string, object> music = null;
        foreach (string path in sdatPaths)
        {
            if (!String.Equals(Path.GetFileNameWithoutExtension(path), "bgm", StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                byte[] sdat = File.ReadAllBytes(path);
                DqixSdatArchive archive = DqixSdat.Read(sdat, path);
                DqixSseq musicSequence = DqixSseq.ReadSdatSequence(sdat, 1, path);
                DqixSequenceRenderResult result = DqixSequenceAudio.RenderFullWav(sdat, archive, musicSequence, DqixSdatIndex.SequenceBank(sdat, 1));
                music = new Dictionary<string, object>
                {
                    { "Sequence", 1 }, { "Milliseconds", result.Milliseconds }, { "SampleRate", result.SampleRate },
                    { "Notes", result.Notes }, { "Voices", result.Voices }, { "Unresolved", result.UnresolvedNotes },
                    { "WavBytes", result.Wav == null ? 0 : result.Wav.Length }, { "Causes", result.CauseSummary() }
                };
            }
            catch (Exception error) { music = new Dictionary<string, object> { { "Refusal", Short(error) } }; }
        }

        DateTime ended = DateTime.UtcNow;
        Dictionary<string, object> summary = new Dictionary<string, object>();
        summary["SchemaVersion"] = 1;
        summary["Method"] = "SSAR records bound with DqixSseqArchive.DqixSseq and rendered with DqixSequenceAudio.RenderFullWav; MIDI with DqixMidiExport. No new audio stack.";
        summary["Sdats"] = sdatPaths;
        summary["SampleRate"] = sampleRate > 0 ? sampleRate : DqixSequenceAudio.SampleRate;
        summary["ExportCeilingMs"] = DqixSequenceAudio.MaxExportMilliseconds;
        summary["Archives"] = archivesTotal; summary["UsedArchives"] = usedArchives; summary["UnusedArchiveRows"] = unusedRows;
        summary["ArchivesRefused"] = archiveRefusals.Count;
        summary["ArchiveRefusals"] = archiveRefusals;
        summary["UsedRecords"] = usedTotal;
        summary["Holes"] = holesTotal;
        summary["DistinctSequences"] = duplicateHashes.Count;
        summary["DuplicateOccurrences"] = duplicateOccurrences;
        summary["Rendered"] = rendered;
        summary["RenderedBytes"] = wavBytes;
        summary["RenderedDurationMs"] = durationMs;
        summary["SmallestWav"] = new Dictionary<string, object> { { "Name", minName }, { "Bytes", minBytes == Int32.MaxValue ? 0 : minBytes } };
        summary["LargestWav"] = new Dictionary<string, object> { { "Name", maxName }, { "Bytes", maxBytes } };
        summary["MidiExported"] = midiDone;
        summary["MidiBytes"] = midiBytes;
        summary["OverCeiling"] = overCeiling;
        Dictionary<string, object> causeTable = new Dictionary<string, object>();
        foreach (KeyValuePair<string, int> pair in causes) causeTable[pair.Key] = pair.Value;
        summary["UnresolvedCauses"] = causeTable;
        summary["MusicComparison"] = music;
        summary["ElapsedSeconds"] = Math.Round((ended - started).TotalSeconds, 2);
        summary["Rows"] = rows.Count;

        string csv = Path.Combine(outDir, "sound-effects.csv");
        using (StreamWriter writer = new StreamWriter(csv, false, new UTF8Encoding(false)))
        {
            writer.WriteLine("sdat,family,name,archive,record,bank,used,duplicate,duplicate_of,ticks,notes,length_ms,voices,unresolved,unsupported,causes,wav_bytes,midi_bytes,refusal,midi_refusal,sequence_hash");
            foreach (DqixSeRow row in rows) WriteRow(writer, row);
        }
        string json = Path.Combine(outDir, "sound-effects-summary.json");
        File.WriteAllText(json, Json.Serialize(summary), new UTF8Encoding(false));
        return json;
    }

    static void WriteRow(StreamWriter writer, DqixSeRow row)
    {
        writer.WriteLine(String.Join(",", new string[] {
            Csv(Path.GetFileName(row.Sdat)), Csv(row.Family), Csv(row.Name),
            row.ArchiveIndex.ToString(Inv), row.RecordIndex.ToString(Inv), row.Bank.ToString(Inv),
            row.Used ? "1" : "0", row.Duplicate ? "1" : "0", Csv(row.DuplicateOf),
            row.Ticks.ToString(Inv), row.Notes.ToString(Inv), row.LengthMs.ToString(Inv),
            row.Voices.ToString(Inv), row.Unresolved.ToString(Inv), row.Unsupported.ToString(Inv),
            Csv(row.Causes), row.WavBytes.ToString(Inv), row.MidiBytes.ToString(Inv),
            Csv(row.Refusal), Csv(row.MidiRefusal), Csv(row.SequenceHash) }));
    }

    static string Csv(string value)
    {
        if (String.IsNullOrEmpty(value)) return "";
        if (value.IndexOfAny(new char[] { ',', '"', '\n', '\r' }) < 0) return value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    static string Hash(byte[] bytes)
    {
        using (SHA256 sha = SHA256.Create())
        {
            byte[] digest = sha.ComputeHash(bytes);
            StringBuilder text = new StringBuilder(digest.Length * 2);
            foreach (byte b in digest) text.Append(b.ToString("x2", Inv));
            return text.ToString();
        }
    }

    static string Short(Exception error)
    {
        string message = error == null ? "unknown error" : error.Message;
        return message.Length <= 300 ? message : message.Substring(0, 300);
    }
}
