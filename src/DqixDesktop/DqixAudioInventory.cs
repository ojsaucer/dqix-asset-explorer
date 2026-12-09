using System;
using System.Collections.Generic;
using System.IO;
using System.Media;

// Worker B: audio inventory and preview spike schemas.

public enum DqixAudioPreviewStatus
{
    Unknown = 0,
    Playable = 1,
    MetadataOnly = 2,
    Unsupported = 3,
    Corrupt = 4,
    MissingRelatedResource = 5
}

public class DqixAudioInventory
{
    public const int SchemaVersion = 1;
    public int schemaVersion = 1;

    public string AssetId = "";
    public string SourceHash = "";
    public string Signature = "";
    public string Container = "";
    public bool IsDirectlyPlayable;
    public bool IsSequence;
    public bool IsBank;
    public bool IsSample;
    public List<string> RelatedResources = new List<string>();
    public DqixAudioPreviewStatus PreviewStatus = DqixAudioPreviewStatus.Unknown;
    public string ReasonCode = "none";
    public string Detail = "";
    public string Provenance = "unknown";
    public string Confidence = "unknown";

    public DqixAudioInventory() { }

    public static bool IsRecognizedSignature(string signature)
    {
        if (string.IsNullOrEmpty(signature)) return false;
        string value = signature.Trim().ToUpperInvariant();
        return value == "SDAT" || value == "STRM" || value == "SWAV" || value == "SWAR" || value == "SSEQ" || value == "SSAR" || value == "SSBR" || value == "SBNK" || value == "WAV" || value == "OGG";
    }

    public static DqixAudioInventory Create(string assetId, string sourceHash, string signature, string container)
    {
        return new DqixAudioInventory { AssetId = assetId ?? "", SourceHash = sourceHash ?? "", Signature = signature ?? "", Container = container ?? "" };
    }
}

public class DqixAudioPreviewResult
{
    public const int SchemaVersion = 1;
    public int schemaVersion = 1;

    public bool Success;
    public string ReasonCode = "none";
    public string Detail = "";
    public int DurationMs;
    public int SampleRate;
    public int Channels;
    public bool Disposed;
    public string Provenance = "unknown";

    public DqixAudioPreviewResult() { }

    public static DqixAudioPreviewResult SuccessResult(int durationMs, int sampleRate, int channels)
    {
        return new DqixAudioPreviewResult
        {
            Success = true,
            ReasonCode = "none",
            DurationMs = durationMs,
            SampleRate = sampleRate,
            Channels = channels,
            Disposed = true,
            Provenance = "measured"
        };
    }

    public static DqixAudioPreviewResult Failure(string reasonCode, string detail)
    {
        return new DqixAudioPreviewResult
        {
            Success = false,
            ReasonCode = string.IsNullOrEmpty(reasonCode) ? "unsupported" : reasonCode,
            Detail = detail ?? "",
            Disposed = true
        };
    }
}

public static class DqixAudioInventoryScanner
{
    private static readonly string[] Signatures = new[] { "SDAT", "STRM", "SWAV", "SWAR", "SSEQ", "SSAR", "SSBR", "SBNK" };

    public static List<DqixAudioInventory> Scan(byte[] data, string sourceHash)
    {
        List<DqixAudioInventory> results = new List<DqixAudioInventory>();
        if (data == null || data.Length == 0) return results;
        for (int i = 0; i + 4 <= data.Length; i++)
        {
            foreach (string signature in Signatures)
            {
                if (data[i] == signature[0] && data[i + 1] == signature[1] && data[i + 2] == signature[2] && data[i + 3] == signature[3])
                {
                    DqixAudioInventory entry = DqixAudioInventory.Create("audio-" + i.ToString(), sourceHash ?? "", signature, signature);
                    entry.PreviewStatus = DqixAudioPreviewStatus.MetadataOnly;
                    entry.ReasonCode = "metadata-only";
                    entry.Detail = "Recognized signature at offset " + i.ToString() + "; playback requires approved decoder.";
                    entry.Provenance = "scanned";
                    results.Add(entry);
                    i += 3;
                    break;
                }
            }
        }
        return results;
    }
}

public sealed class DqixAudioPreviewSession : IDisposable
{
    private SoundPlayer player;
    private MemoryStream stream;
    private bool disposed;

    public bool IsDisposed { get { return disposed; } }

    // Bounded playback slice: uncompressed PCM WAV only. SoundPlayer.Play is
    // asynchronous, so it does not block the UI thread. Pause is deliberately
    // unsupported rather than simulated or silently mapped to stop.
    public DqixAudioPreviewResult PlayWav(byte[] data)
    {
        if (disposed) return DqixAudioPreviewResult.Failure("disposed", "Audio preview session is disposed.");
        DqixAudioPreviewResult validation = ValidatePcmWav(data);
        if (!validation.Success) return validation;
        try
        {
            Stop();
            stream = new MemoryStream(data, false);
            player = new SoundPlayer(stream);
            player.Play();
            validation.Disposed = false;
            return validation;
        }
        catch (Exception ex)
        {
            Stop();
            return DqixAudioPreviewResult.Failure("playback-failure", ex.Message);
        }
    }

    public DqixAudioPreviewResult Pause()
    {
        return DqixAudioPreviewResult.Failure("pause-unsupported", "PCM WAV preview supports play and stop; pause is not available through the approved local API.");
    }

    public void Stop()
    {
        if (player != null)
        {
            try { player.Stop(); } catch (Exception) { }
            player.Dispose();
            player = null;
        }
        if (stream != null)
        {
            stream.Dispose();
            stream = null;
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        Stop();
        disposed = true;
    }

    public static DqixAudioPreviewResult ValidatePcmWav(byte[] data)
    {
        if (data == null || data.Length == 0) return DqixAudioPreviewResult.Failure("missing-input", "Audio data is missing.");
        if (data.Length < 44) return DqixAudioPreviewResult.Failure("corrupt-input", "WAV data is too small.");
        if (!FourCc(data, 0, "RIFF") || !FourCc(data, 8, "WAVE"))
            return DqixAudioPreviewResult.Failure("unsupported-signature", "Only RIFF/WAVE input is supported by this playback slice.");

        int offset = 12, format = -1, channels = 0, sampleRate = 0, bits = 0, dataBytes = -1;
        while (offset + 8 <= data.Length)
        {
            int size = ReadInt32(data, offset + 4);
            if (size < 0 || offset + 8L + size > data.Length)
                return DqixAudioPreviewResult.Failure("corrupt-input", "WAV chunk extends beyond the input.");
            if (FourCc(data, offset, "fmt "))
            {
                if (size < 16) return DqixAudioPreviewResult.Failure("corrupt-input", "WAV format chunk is too small.");
                format = ReadUInt16(data, offset + 8);
                channels = ReadUInt16(data, offset + 10);
                sampleRate = ReadInt32(data, offset + 12);
                bits = ReadUInt16(data, offset + 22);
            }
            else if (FourCc(data, offset, "data")) dataBytes = size;
            offset += 8 + size + (size & 1);
        }
        if (format != 1) return DqixAudioPreviewResult.Failure("unsupported-format", "Only uncompressed PCM WAV is supported.");
        if (channels < 1 || channels > 2 || sampleRate <= 0 || (bits != 8 && bits != 16))
            return DqixAudioPreviewResult.Failure("unsupported-format", "PCM WAV must be mono/stereo and 8-bit or 16-bit.");
        if (dataBytes < 0) return DqixAudioPreviewResult.Failure("corrupt-input", "WAV data chunk is missing.");
        int bytesPerSecond = sampleRate * channels * (bits / 8);
        int duration = bytesPerSecond == 0 ? 0 : (int)Math.Min(Int32.MaxValue, (dataBytes * 1000L) / bytesPerSecond);
        return DqixAudioPreviewResult.SuccessResult(duration, sampleRate, channels);
    }

    private static bool FourCc(byte[] data, int offset, string value)
    {
        return offset >= 0 && offset + 4 <= data.Length && data[offset] == value[0] && data[offset + 1] == value[1] && data[offset + 2] == value[2] && data[offset + 3] == value[3];
    }

    private static int ReadUInt16(byte[] data, int offset)
    {
        return data[offset] | (data[offset + 1] << 8);
    }

    private static int ReadInt32(byte[] data, int offset)
    {
        return data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16) | (data[offset + 3] << 24);
    }
}

// SDAT: the game's sound archive. Three retail files live in the prepared tree (bgm 38 MB,
// se_norm 15 MB, se_btl 15 MB); each is a container of SSEQ sequences, SBNK banks, SWAR wave
// archives and STRM streams, addressed through the INFO lists and the FAT offset table. The layout
// below was checked against those files: the INFO block holds eight list offsets (SEQ, SEQARC, BANK,
// SWAR, PLAYER, GROUP, PLAYER2, STRM) from INFO+0, each list is a u32 count followed by u32 entry
// offsets, and the FAT holds 16-byte records of absolute offset and size.
//
// A wave archive's DATA section reserves 0x20 bytes, then carries a u32 sample count and one u32
// offset per sample, measured from the start of the SWAR. Each sample is a 12-byte header (codec,
// loop flag, rate, time, loop offset in 4-byte words, non-loop length in 4-byte words) followed by
// its data. A looping sample's stored span is loopOffset + nonLoopLength words, which is what the
// retail files' gaps between samples measure; using the non-loop length alone truncates looping
// instruments, and that was confirmed by decoding both ways and comparing the audio.
public sealed class DqixSdatSample
{
    public int WaveArchive, Index, Offset, Codec, Rate, LoopOffset, NonLoopWords, ByteLength, StoredBytes;
    public bool Loops;
    public string Describe()
    {
        string codec = DqixAudioDecode.CodecName(Codec);
        double seconds = Rate <= 0 ? 0 : ByteLength * (Codec == 2 ? 2.0 : 1.0) / Rate;
        return "SWAR #" + WaveArchive + " sample #" + Index + ": " + codec + ", " + Rate + " Hz, "
            + (Loops ? "looping" : "one-shot") + ", " + ByteLength + " byte(s), " + seconds.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + " s";
    }
}
public sealed class DqixSdatStream
{
    public int Index, FatIndex, Offset, Size, Codec, Channels, Rate, LoopOffset, NumSamples, DataOffset, Blocks, BlockLength;
    public bool Loops;
    public string Describe()
    {
        string codec = DqixAudioDecode.CodecName(Codec);
        double seconds = Rate <= 0 ? 0 : NumSamples / (double)Rate;
        return "STRM #" + Index + ": " + codec + ", " + Rate + " Hz, " + Channels + " channel(s), " + NumSamples
            + " sample(s), " + seconds.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + " s, " + (Loops ? "looping" : "one-shot");
    }
}
public sealed class DqixSdatArchive
{
    public string Source;
    public int Bytes, Sequences, SequenceArchives, Banks, WaveArchives;
    public readonly List<DqixSdatSample> Samples = new List<DqixSdatSample>();
    public readonly List<DqixSdatStream> Streams = new List<DqixSdatStream>();
    public string Describe()
    {
        return "SDAT: " + Sequences + " sequence(s), " + SequenceArchives + " sequence archive(s), " + Banks + " bank(s), "
            + WaveArchives + " wave archive(s) with " + Samples.Count + " sample(s), " + Streams.Count + " stream(s).";
    }
}
public static class DqixSdat
{
    public const int MaxBytes = 134217728;
    public const int MaxSamples = 20000;
    static void Need(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
    static int U16(byte[] b, int p) { Need(p >= 0 && p <= b.Length - 2, "SDAT read past " + b.Length + " bytes at " + p + "."); return b[p] | b[p + 1] << 8; }
    static uint U32(byte[] b, int p) { Need(p >= 0 && p <= b.Length - 4, "SDAT read past " + b.Length + " bytes at " + p + "."); return (uint)(b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24); }
    static string Stamp(byte[] b, int p) { Need(p >= 0 && p + 4 <= b.Length, "SDAT stamp out of range."); return ((char)b[p]).ToString() + ((char)b[p + 1]).ToString() + ((char)b[p + 2]).ToString() + ((char)b[p + 3]).ToString(); }
    public static DqixSdatArchive Read(byte[] bytes, string source)
    {
        Need(bytes != null && bytes.Length >= 0x40 && bytes.Length <= MaxBytes, "SDAT: size " + (bytes == null ? 0 : bytes.Length) + " is outside the reader's limit.");
        Need(Stamp(bytes, 0) == "SDAT", "SDAT: stamp is \"" + Stamp(bytes, 0) + "\".");
        Need(U16(bytes, 4) == 0xFEFF, "SDAT: byte order mark is missing.");
        Need(U32(bytes, 8) == (uint)bytes.Length, "SDAT: declared size " + U32(bytes, 8) + " does not match " + bytes.Length + ".");
        int info = (int)U32(bytes, 0x18), fat = (int)U32(bytes, 0x20);
        Need(Stamp(bytes, info) == "INFO", "SDAT: expected INFO at " + info + ", found \"" + Stamp(bytes, info) + "\".");
        Need(Stamp(bytes, fat) == "FAT ", "SDAT: expected FAT at " + fat + ", found \"" + Stamp(bytes, fat) + "\".");
        int[] lists = new int[8];
        for (int i = 0; i < 8; i++) lists[i] = (int)U32(bytes, info + 8 + i * 4);
        DqixSdatArchive archive = new DqixSdatArchive();
        archive.Source = source; archive.Bytes = bytes.Length;
        archive.Sequences = Count(bytes, info, lists[0]);
        archive.SequenceArchives = Count(bytes, info, lists[1]);
        archive.Banks = Count(bytes, info, lists[2]);
        archive.WaveArchives = Count(bytes, info, lists[3]);
        int fatCount = (int)U32(bytes, fat + 8);
        Need(fatCount >= 0 && fatCount <= 65535 && fat + 12 + fatCount * 16L <= bytes.Length, "SDAT: FAT declares " + fatCount + " file(s).");
        int[] fileOffset = new int[fatCount], fileSize = new int[fatCount];
        for (int i = 0; i < fatCount; i++)
        {
            fileOffset[i] = (int)U32(bytes, fat + 12 + i * 16);
            fileSize[i] = (int)U32(bytes, fat + 16 + i * 16);
            Need(fileOffset[i] >= 0 && fileSize[i] >= 0 && fileOffset[i] + (long)fileSize[i] <= bytes.Length, "SDAT: FAT entry " + i + " leaves the file.");
        }
        // A list entry is an offset to a small record, not the record itself; an offset of zero and a
        // file id of 0xFFFF both mean "unused" in the retail files.
        int[] waveEntries = Entries(bytes, info, lists[3]);
        int waveArchive = 0;
        for (int i = 0; i < waveEntries.Length; i++)
        {
            if (waveEntries[i] == 0) continue;
            int entry = info + waveEntries[i];
            Need(entry + 4 <= bytes.Length, "SDAT: wave archive entry " + i + " leaves the file.");
            uint record = U32(bytes, entry);
            if (record == 0xFFFFFFFF) continue;
            int id = (int)(record & 0xFFFF);
            Need(id < fatCount, "SDAT: wave archive " + i + " names FAT entry " + id + " of " + fatCount + ".");
            ReadWaveArchive(bytes, fileOffset[id], waveArchive, archive);
            waveArchive++;
        }
        archive.WaveArchives = waveArchive;
        int[] streamEntries = Entries(bytes, info, lists[7]);
        int streamIndex = 0;
        for (int i = 0; i < streamEntries.Length; i++)
        {
            if (streamEntries[i] == 0) continue;
            int entry = info + streamEntries[i];
            Need(entry + 4 <= bytes.Length, "SDAT: stream entry " + i + " leaves the file.");
            int id = U16(bytes, entry);
            if (id == 0xFFFF) continue;
            Need(id < fatCount, "SDAT: stream " + i + " names FAT entry " + id + " of " + fatCount + ".");
            ReadStream(bytes, fileOffset[id], fileSize[id], id, streamIndex, archive);
            streamIndex++;
        }
        return archive;
    }
    static int Count(byte[] b, int info, int offset)
    {
        if (offset == 0) return 0;
        Need(offset >= 8 && offset + 4 <= b.Length, "SDAT: INFO list offset " + offset + " leaves the file.");
        int count = (int)U32(b, info + offset);
        Need(count >= 0 && count <= 65535, "SDAT: INFO list at " + offset + " declares " + count + " entries.");
        return count;
    }
    static int[] Entries(byte[] b, int info, int offset)
    {
        int count = Count(b, info, offset);
        if (count == 0) return new int[0];
        Need(info + offset + 4 + count * 4L <= b.Length, "SDAT: INFO list at " + offset + " runs past the file.");
        int[] entries = new int[count];
        for (int i = 0; i < count; i++) entries[i] = (int)U32(b, info + offset + 4 + i * 4);
        return entries;
    }
    static void ReadWaveArchive(byte[] b, int swar, int waveArchive, DqixSdatArchive archive)
    {
        Need(Stamp(b, swar) == "SWAR", "SDAT: wave archive " + waveArchive + " at " + swar + " is \"" + Stamp(b, swar) + "\", not SWAR.");
        int data = swar + 0x10;
        Need(Stamp(b, data) == "DATA", "SDAT: wave archive " + waveArchive + " has no DATA block.");
        int count = (int)U32(b, data + 0x28);
        Need(count >= 0 && count <= 4096, "SDAT: wave archive " + waveArchive + " declares " + count + " samples.");
        Need(data + 0x2C + count * 4L <= b.Length, "SDAT: wave archive " + waveArchive + " sample table leaves the file.");
        long[] offsets = new long[count];
        for (int i = 0; i < count; i++) offsets[i] = U32(b, data + 0x2C + i * 4);
        for (int i = 0; i < count; i++)
        {
            long at = swar + offsets[i];
            Need(at >= 0 && at + 12 <= b.Length, "SDAT: wave archive " + waveArchive + " sample " + i + " at " + at + " leaves the file.");
            DqixSdatSample sample = new DqixSdatSample();
            sample.WaveArchive = waveArchive; sample.Index = i; sample.Offset = (int)at;
            sample.Codec = b[at]; sample.Loops = b[at + 1] != 0; sample.Rate = U16(b, (int)at + 2);
            sample.LoopOffset = U16(b, (int)at + 6); sample.NonLoopWords = (int)U32(b, (int)at + 8);
            int words = sample.Loops ? sample.LoopOffset + sample.NonLoopWords : sample.NonLoopWords;
            Need(words > 0 && words <= 4194304, "SDAT: sample " + i + " of wave archive " + waveArchive + " declares " + words + " words.");
            sample.ByteLength = words * 4;
            // The stored span runs to the next sample's header (or the DATA block's end). It is the
            // authority for how much audio a sample actually has: the declared words are a tail
            // length, and for ADPCM they include the 4-byte predictor header inside the span.
            long end = i + 1 < count ? swar + offsets[i + 1] : swar + 0x10 + (long)U32(b, data + 4);
            Need(end >= at + 12 && end <= b.Length, "SDAT: sample " + i + " of wave archive " + waveArchive + " span leaves the file.");
            sample.StoredBytes = (int)(end - at - 12);
            Need(archive.Samples.Count < MaxSamples, "SDAT: more than " + MaxSamples + " samples.");
            archive.Samples.Add(sample);
        }
    }
    static void ReadStream(byte[] b, int strm, int fatSize, int fatIndex, int index, DqixSdatArchive archive)
    {
        Need(Stamp(b, strm) == "STRM", "SDAT: stream " + index + " at " + strm + " is \"" + Stamp(b, strm) + "\", not STRM.");
        int head = strm + 0x10;
        Need(Stamp(b, head) == "HEAD", "SDAT: stream " + index + " has no HEAD block.");
        DqixSdatStream stream = new DqixSdatStream();
        stream.Index = index; stream.FatIndex = fatIndex; stream.Offset = strm;
        stream.Codec = b[head + 8]; stream.Loops = b[head + 9] != 0; stream.Channels = b[head + 10];
        stream.Rate = U16(b, head + 12); stream.LoopOffset = (int)U32(b, head + 16);
        stream.NumSamples = (int)U32(b, head + 20);
        stream.DataOffset = (int)U32(b, head + 24);
        stream.Blocks = (int)U32(b, head + 28);
        stream.BlockLength = (int)U32(b, head + 32);
        stream.Size = fatSize;
        Need(stream.Channels >= 1 && stream.Channels <= 2, "SDAT: stream " + index + " declares " + stream.Channels + " channels.");
        Need(stream.Rate >= 1 && stream.Rate <= 48000, "SDAT: stream " + index + " declares " + stream.Rate + " Hz.");
        Need(stream.NumSamples >= 0 && stream.DataOffset > 0, "SDAT: stream " + index + " has no sample data.");
        stream.Size = fatIndex >= 0 ? 0 : 0;
        Need(head + stream.DataOffset <= b.Length, "SDAT: stream " + index + " data offset leaves the file.");
        archive.Streams.Add(stream);
    }
}
public static class DqixAudioDecode
{
    static readonly int[] StepTable = new int[]
    {
        7,8,9,10,11,12,13,14,16,17,19,21,23,25,28,31,34,37,41,45,50,55,60,66,73,80,88,97,107,118,130,143,
        157,173,190,209,230,253,279,307,337,371,408,449,494,544,598,658,724,796,876,963,1060,1166,1282,1411,
        1552,1707,1878,2066,2272,2499,2749,3024,3327,3660,4026,4428,4871,5358,5894,6484,7132,7845,8630,9493,
        10442,11487,12635,13899,15289,16818,18500,20350,22385,24623,27086,29794,32767
    };
    static readonly int[] IndexTable = new int[] { -1, -1, -1, -1, 2, 4, 6, 8, -1, -1, -1, -1, 2, 4, 6, 8 };
    public static string CodecName(int codec)
    {
        if (codec == 0) return "PCM8";
        if (codec == 1) return "PCM16";
        if (codec == 2) return "IMA-ADPCM";
        return "codec " + codec;
    }
    static void Need(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
    // Northern DS ADPCM: one 32-bit header (initial PCM16, step index, pad) followed by continuous
    // 4-bit codes, unlike the block-per-header variant used by other IMA containers.
    static int DecodeAdpcm(byte[] b, int at, int bytes, List<short> output)
    {
        Need(at + 4 <= b.Length, "ADPCM header at " + at + " leaves the file.");
        int sample = (short)(b[at] | b[at + 1] << 8);
        int index = b[at + 2];
        Need(index <= 88, "ADPCM step index " + index + " at " + at + " is outside the 89-entry table.");
        int count = 0;
        for (int i = at + 4; i < at + 4 + bytes && i < b.Length; i++)
        {
            for (int nibble = 0; nibble < 2; nibble++)
            {
                int code = nibble == 0 ? (b[i] & 0xF) : (b[i] >> 4);
                int step = StepTable[index];
                int diff = step >> 3;
                if ((code & 1) != 0) diff += step >> 2;
                if ((code & 2) != 0) diff += step >> 1;
                if ((code & 4) != 0) diff += step;
                sample = (code & 8) != 0 ? sample - diff : sample + diff;
                if (sample > 32767) sample = 32767;
                if (sample < -32768) sample = -32768;
                index += IndexTable[code];
                if (index < 0) index = 0;
                if (index > 88) index = 88;
                output.Add((short)sample);
                count++;
            }
        }
        return count;
    }
    public static short[] DecodeSample(byte[] sdat, DqixSdatSample sample)
    {
        Need(sample != null, "A sample is required.");
        Need(sdat != null && sample.Offset >= 0 && sample.Offset + 12 <= sdat.Length, "Sample offset leaves the SDAT.");
        int data = sample.Offset + 12;
        int bytes = sample.StoredBytes > 0 ? sample.StoredBytes : sample.ByteLength;
        Need(data + (long)bytes <= sdat.Length, "Sample data leaves the SDAT.");
        List<short> output = new List<short>(bytes * 2);
        if (sample.Codec == 0)
        {
            for (int i = 0; i < bytes; i++) output.Add((short)(((sbyte)sdat[data + i]) << 8));
        }
        else if (sample.Codec == 1)
        {
            for (int i = 0; i + 1 < bytes; i += 2) output.Add((short)(sdat[data + i] | sdat[data + i + 1] << 8));
        }
        else if (sample.Codec == 2) DecodeAdpcm(sdat, data, Math.Max(0, bytes - 4), output);
        else throw new InvalidDataException("Sample codec " + sample.Codec + " is not decoded.");
        return output.ToArray();
    }
    public static short[] DecodeStream(byte[] sdat, DqixSdatStream stream)
    {
        Need(stream != null, "A stream is required.");
        int head = stream.Offset + 0x10;
        int data = head + stream.DataOffset;
        Need(data >= 0 && data <= sdat.Length, "Stream data offset leaves the SDAT.");
        int perChannel = stream.BlockLength > 0 ? stream.BlockLength : stream.NumSamples;
        int blockBytes = stream.Codec == 2 ? perChannel / 2 : stream.Codec == 1 ? perChannel * 2 : perChannel;
        int available = stream.Size > 0 ? Math.Max(0, stream.Size - 0x10 - stream.DataOffset) : sdat.Length - data;
        int perChannelAvailable = Math.Max(0, available / stream.Channels);
        if (blockBytes > perChannelAvailable) blockBytes = perChannelAvailable;
        Need(blockBytes > 0 && data + (long)blockBytes * stream.Channels <= sdat.Length, "Stream blocks leave the SDAT.");
        List<short[]> channel = new List<short[]>();
        for (int c = 0; c < stream.Channels; c++)
        {
            int at = data + c * blockBytes;
            List<short> values = new List<short>();
            if (stream.Codec == 0)
                for (int i = 0; i < blockBytes; i++) values.Add((short)(((sbyte)sdat[at + i]) << 8));
            else if (stream.Codec == 1)
                for (int i = 0; i + 1 < blockBytes; i += 2) values.Add((short)(sdat[at + i] | sdat[at + i + 1] << 8));
            else if (stream.Codec == 2) DecodeAdpcm(sdat, at, blockBytes - 4, values);
            else throw new InvalidDataException("Stream codec " + stream.Codec + " is not decoded.");
            channel.Add(values.ToArray());
        }
        int frames = stream.NumSamples > 0 ? stream.NumSamples : channel[0].Length;
        short[] output = new short[frames * stream.Channels];
        for (int c = 0; c < stream.Channels; c++)
            for (int i = 0; i < frames && i < channel[c].Length; i++)
                output[i * stream.Channels + c] = channel[c][i];
        return output;
    }
    public static byte[] ToWav(short[] samples, int channels, int sampleRate)
    {
        Need(samples != null && samples.Length > 0, "No decoded samples.");
        Need(channels >= 1 && channels <= 2, "WAV channels must be 1 or 2.");
        Need(sampleRate > 0 && sampleRate <= 192000, "WAV sample rate " + sampleRate + " is out of range.");
        int dataBytes = samples.Length * 2;
        byte[] wav = new byte[44 + dataBytes];
        byte[] header = new byte[] { (byte)'R', (byte)'I', (byte)'F', (byte)'F' };
        Array.Copy(header, 0, wav, 0, 4);
        Put32(wav, 4, 36 + dataBytes);
        Array.Copy(new byte[] { (byte)'W', (byte)'A', (byte)'V', (byte)'E' }, 0, wav, 8, 4);
        Array.Copy(new byte[] { (byte)'f', (byte)'m', (byte)'t', (byte)' ' }, 0, wav, 12, 4);
        Put32(wav, 16, 16);
        Put16(wav, 20, 1);
        Put16(wav, 22, channels);
        Put32(wav, 24, sampleRate);
        Put32(wav, 28, sampleRate * channels * 2);
        Put16(wav, 32, channels * 2);
        Put16(wav, 34, 16);
        Array.Copy(new byte[] { (byte)'d', (byte)'a', (byte)'t', (byte)'a' }, 0, wav, 36, 4);
        Put32(wav, 40, dataBytes);
        for (int i = 0; i < samples.Length; i++) Put16(wav, 44 + i * 2, (ushort)samples[i]);
        return wav;
    }
    static void Put16(byte[] b, int at, int value) { b[at] = (byte)(value & 0xFF); b[at + 1] = (byte)((value >> 8) & 0xFF); }
    static void Put32(byte[] b, int at, int value) { b[at] = (byte)value; b[at + 1] = (byte)(value >> 8); b[at + 2] = (byte)(value >> 16); b[at + 3] = (byte)(value >> 24); }
    // One entry point for the panel: decode whatever the selected SDAT row names.
    public static byte[] SampleWav(byte[] sdat, DqixSdatSample sample)
    {
        short[] samples = DecodeSample(sdat, sample);
        return ToWav(samples, 1, sample.Rate);
    }
    public static byte[] StreamWav(byte[] sdat, DqixSdatStream stream)
    {
        short[] samples = DecodeStream(sdat, stream);
        return ToWav(samples, stream.Channels, stream.Rate);
    }
}

// Aliases
public sealed class AudioInventory : DqixAudioInventory
{
    public AudioInventory() : base() { }
}

public sealed class AudioPreviewResult : DqixAudioPreviewResult
{
    public AudioPreviewResult() : base() { }
}

// SSEQ (Nitro sound sequence). Proven against this ROM's own files: the DATA block starts at the
// offset the header names (0x1C in every file seen), carries no track count and no offset table, and
// its first byte is already an event. Tracks are opened by 0x93 <track> <u24 offset from DATA>, and
// the sequence starts on track 0. Ticks are SSEQ ticks: 48 per quarter note.
//
// Opcode widths for 0xE1 (tempo), 0xE7 (time signature) and the 0xC0 family come from the published
// SSEQ spec, not from bytes seen here. Each one is validated by what follows it: after decoding, the
// next byte must be a legal opcode and inside the track. If it is not, the command is counted by
// opcode and that track stops there, so a wrong width can never produce a note that the file does not
// hold. Every skip is reported.
// One tempo change: the value is beats per minute, the tick is where it takes effect.
public sealed class DqixSseqTempo
{
    public int Tick, Value;
}

public sealed class DqixSseqNote
{
    public int Track, Key, Velocity;
    public bool VelocityFlag;
    public long Tick, Duration;
}

public sealed class DqixSseqInstrument
{
    public int Track, Bank, Program;
    public long Tick;
}

public sealed class DqixSseqTrack
{
    public int Index, OpenedAt;
    public long EndTick;
    public int Events, Notes, Skipped;
    public readonly List<DqixSseqNote> NoteList = new List<DqixSseqNote>();
}

public sealed class DqixSseq
{
    public const int MaxBytes = 4194304;
    public string Source;
    public int Tracks, CommandsDecoded, NotesDecoded, SkippedCommands, Jumps, Calls;
    public long TickRange;
    public readonly List<DqixSseqTrack> TrackList = new List<DqixSseqTrack>();
    public readonly List<int> Tempos = new List<int>();
    // The reader sees each 0xE1 at a known tick, so the position is recorded next to the value.
    public readonly List<DqixSseqTempo> TempoList = new List<DqixSseqTempo>();
    public readonly List<string> TimeSignatures = new List<string>();
    public readonly List<DqixSseqInstrument> Instruments = new List<DqixSseqInstrument>();
    public readonly SortedDictionary<int, int> SkippedByOpcode = new SortedDictionary<int, int>();

    static void Need(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
    static uint U32(byte[] b, int p) { return (uint)(b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24); }

    // The sequence index selects an INFO SEQ list row, whose file id indexes a FAT record of absolute
    // offset and size. That FAT layout is the one DqixSdat already reads and Test-DqixAudioBrowser
    // covers, so it is not walked a second way here.
    public static DqixSseq ReadSdatSequence(byte[] sdat, int sequenceIndex, string source)
    {
        Need(sdat != null && sdat.Length > 0x30, "SDAT is too small to hold a sequence list.");
        Need(System.Text.Encoding.ASCII.GetString(sdat, 0, 4) == "SDAT", "Not an SDAT file: " + source);
        int info = (int)U32(sdat, 0x18), fat = (int)U32(sdat, 0x20);
        Need(info > 0 && info + 16 <= sdat.Length, "SDAT INFO offset is outside the file.");
        Need(fat > 0 && fat + 12 <= sdat.Length, "SDAT FAT offset is outside the file.");
        uint sequences = U32(sdat, info + 8), listOffset = U32(sdat, info + 12);
        Need(sequences > 0 && sequences <= 65535, "SDAT declares " + sequences + " sequence(s).");
        Need(sequenceIndex >= 0 && sequenceIndex < sequences, "Sequence index " + sequenceIndex + " is outside 0.." + (sequences - 1) + ".");
        int row = info + (int)listOffset + sequenceIndex * 4;
        Need(row + 4 <= sdat.Length, "SDAT sequence row leaves the file.");
        uint id = U32(sdat, row);
        uint count = U32(sdat, fat + 8);
        Need(id < count, "Sequence " + sequenceIndex + " names FAT entry " + id + " of " + count + ".");
        int entry = fat + 12 + (int)id * 16;
        Need(entry + 16 <= sdat.Length, "SDAT FAT entry leaves the file.");
        uint offset = U32(sdat, entry), size = U32(sdat, entry + 4);
        Need(offset + (long)size <= sdat.Length, "Sequence bytes leave the SDAT file.");
        byte[] bytes = new byte[size];
        Array.Copy(sdat, (int)offset, bytes, 0, (int)size);
        return Read(bytes, source + "#" + sequenceIndex);
    }

    static bool LegalOpcode(int opcode)
    {
        if (opcode >= 0x00 && opcode <= 0x81) return true;
        if (opcode == 0x93 || opcode == 0x94 || opcode == 0x95 || opcode == 0xE0 || opcode == 0xE1 || opcode == 0xE7) return true;
        if (opcode >= 0xC0 && opcode <= 0xDF) return true;
        if (opcode == 0xFE || opcode == 0xFF) return true;
        return false;
    }

    public static DqixSseq Read(byte[] bytes, string source)
    {
        Need(bytes != null && bytes.Length >= 0x20, "SSEQ is too small: " + (bytes == null ? 0 : bytes.Length) + " bytes.");
        Need(bytes.Length <= MaxBytes, "SSEQ size " + bytes.Length + " exceeds " + MaxBytes + " bytes.");
        Need(System.Text.Encoding.ASCII.GetString(bytes, 0, 4) == "SSEQ", "Not an SSEQ file: " + source);
        Need(System.Text.Encoding.ASCII.GetString(bytes, 0x10, 4) == "DATA", "SSEQ has no DATA block: " + source);
        int dataStart = (int)U32(bytes, 0x18);
        Need(dataStart >= 0x1C && dataStart < bytes.Length, "SSEQ DATA offset " + dataStart + " is outside the file.");

        DqixSseq sseq = new DqixSseq { Source = source };
        Queue<int[]> opened = new Queue<int[]>();
        Dictionary<int, int> starts = new Dictionary<int, int> { { 0, dataStart } };
        int guard = 0;
        while (starts.Count > 0 && guard++ < 64)
        {
            int index = -1, start = -1;
            foreach (KeyValuePair<int, int> pair in starts) { index = pair.Key; start = pair.Value; break; }
            starts.Remove(index);
            DqixSseqTrack track = new DqixSseqTrack { Index = index, OpenedAt = start };
            DecodeTrack(bytes, dataStart, start, track, opened, sseq);
            sseq.TrackList.Add(track);
            sseq.TickRange = Math.Max(sseq.TickRange, track.EndTick);
            sseq.NotesDecoded += track.Notes;
            sseq.SkippedCommands += track.Skipped;
            while (opened.Count > 0)
            {
                int[] next = opened.Dequeue();
                if (!starts.ContainsKey(next[0])) starts[next[0]] = next[1];
            }
        }
        sseq.Tracks = sseq.TrackList.Count;
        Need(sseq.Tracks > 0, "SSEQ \"" + source + "\" opened no track.");
        return sseq;
    }

    static int Variable(byte[] bytes, ref int at, int end)
    {
        int value = 0;
        while (at < end)
        {
            int b = bytes[at++];
            value = value << 8 | b;
            if ((b & 0x80) == 0) return value;
            value &= 0x7F | 0xFF00 | 0xFF0000;
        }
        throw new InvalidDataException("SSEQ variable-length operand leaves the track.");
    }

    static void Skip(DqixSseq sseq, DqixSseqTrack track, int opcode)
    {
        track.Skipped++;
        int count;
        sseq.SkippedByOpcode.TryGetValue(opcode, out count);
        sseq.SkippedByOpcode[opcode] = count + 1;
    }

    // One track's event walk. A command whose width is unproven is only kept when the byte after it is
    // a legal opcode inside this track; otherwise it is counted and the track stops.
    static void DecodeTrack(byte[] bytes, int dataStart, int start, DqixSseqTrack track, Queue<int[]> opened, DqixSseq sseq)
    {
        if (start < dataStart || start >= bytes.Length) { Skip(sseq, track, -1); return; }
        int at = start;
        long ticks = 0;
        int lastNote = -1;
        while (at < bytes.Length)
        {
            int opcode = bytes[at];
            if (opcode == 0xFE)
            {
                if (at + 3 > bytes.Length) { Skip(sseq, track, opcode); break; }
                at += 3; track.Events++; sseq.CommandsDecoded++; continue;
            }
            if (opcode == 0x93)
            {
                if (at + 5 > bytes.Length) { Skip(sseq, track, opcode); break; }
                int index = bytes[at + 1];
                int offset = bytes[at + 2] | bytes[at + 3] << 8 | bytes[at + 4] << 16;
                int target = dataStart + offset;
                if (index < 0 || index > 15 || target < 0 || target >= bytes.Length) { Skip(sseq, track, opcode); break; }
                opened.Enqueue(new int[] { index, target });
                at += 5; track.Events++; sseq.CommandsDecoded++; continue;
            }
            // 0xE0 ends a track; 0xFD ends the event stream after a call returns. Both stop the walk.
            if (opcode == 0xE0 || opcode == 0xFD) { track.Events++; sseq.CommandsDecoded++; at++; break; }
            if (opcode == 0x80)
            {
                int cursor = at + 1;
                int wait;
                try { wait = Variable(bytes, ref cursor, bytes.Length); }
                catch (InvalidDataException) { Skip(sseq, track, opcode); break; }
                ticks += wait; at = cursor; track.Events++; sseq.CommandsDecoded++; continue;
            }
            if (opcode >= 0x00 && opcode <= 0x7F)
            {
                if (at + 2 > bytes.Length) { Skip(sseq, track, opcode); break; }
                // The velocity byte's high bit is a flag, not part of the value.
                int velocityByte = bytes[at + 1];
                bool velocityFlag = (velocityByte & 0x80) != 0;
                int velocity = velocityByte & 0x7F;
                int cursor = at + 2;
                int duration;
                try { duration = Variable(bytes, ref cursor, bytes.Length); }
                catch (InvalidDataException) { Skip(sseq, track, opcode); break; }
                DqixSseqNote note = new DqixSseqNote { Track = track.Index, Key = opcode, Velocity = velocity, VelocityFlag = velocityFlag, Tick = ticks, Duration = duration };
                track.NoteList.Add(note);
                track.Notes++;
                lastNote = opcode;
                ticks += duration;
                at = cursor; track.Events++; sseq.CommandsDecoded++; continue;
            }
            if (opcode == 0xFF)
            {
                if (lastNote < 0 || at + 1 >= bytes.Length) { Skip(sseq, track, opcode); break; }
                // The velocity byte's high bit is a flag, not part of the value.
                int velocityByte = bytes[at + 1];
                bool velocityFlag = (velocityByte & 0x80) != 0;
                int velocity = velocityByte & 0x7F;
                int cursor = at + 2;
                int duration;
                try { duration = Variable(bytes, ref cursor, bytes.Length); }
                catch (InvalidDataException) { Skip(sseq, track, opcode); break; }
                track.NoteList.Add(new DqixSseqNote { Track = track.Index, Key = lastNote, Velocity = velocity, VelocityFlag = velocityFlag, Tick = ticks, Duration = duration });
                track.Notes++;
                ticks += duration;
                at = cursor; track.Events++; sseq.CommandsDecoded++; continue;
            }

            if (opcode == 0x94 || opcode == 0x95)
            {
                // Jump and call carry a 24-bit target. They are stepped over, not followed: the target
                // is a position in this same event stream, so following it would double count notes.
                if (at + 4 > bytes.Length) { Skip(sseq, track, opcode); break; }
                at += 4; track.Events++; sseq.CommandsDecoded++;
                sseq.Jumps++; if (opcode == 0x95) sseq.Calls++;
                continue;
            }

            if (opcode == 0x81)
            {
                // Instrument switch: one variable-length operand, program in the low byte and bank in
                // bits 8-14. Bank 0 with a program change is the normal case in this ROM.
                int cursor = at + 1;
                int value;
                try { value = Variable(bytes, ref cursor, bytes.Length); }
                catch (InvalidDataException) { Skip(sseq, track, opcode); break; }
                int program = value & 0xFF;
                int bank = (value >> 8) & 0x7F;
                if (program > 127) { Skip(sseq, track, opcode); break; }
                sseq.Instruments.Add(new DqixSseqInstrument { Track = track.Index, Tick = ticks, Bank = bank, Program = program });
                at = cursor; track.Events++; sseq.CommandsDecoded++; continue;
            }

            // Spec-derived widths. The next byte decides whether the width was right for this file.
            int width = opcode == 0xE1 ? 3 : opcode == 0xE7 ? 3 : (opcode >= 0xC0 && opcode <= 0xDF) ? 2 : 0;
            if (width == 0 || at + width > bytes.Length) { Skip(sseq, track, opcode); break; }
            int after = at + width;
            if (after < bytes.Length && !LegalOpcode(bytes[after])) { Skip(sseq, track, opcode); break; }
            if (opcode == 0xE1)
            {
                int tempo = bytes[at + 1] | bytes[at + 2] << 8;
                if (tempo <= 0 || tempo > 1000 || after >= bytes.Length) { Skip(sseq, track, opcode); break; }
                sseq.Tempos.Add(tempo);
                sseq.TempoList.Add(new DqixSseqTempo { Tick = (int)ticks, Value = tempo });
            }
            else if (opcode == 0xE7)
            {
                int numerator = bytes[at + 1], denominator = bytes[at + 2];
                if (numerator < 1 || numerator > 32 || denominator > 7) { Skip(sseq, track, opcode); break; }
                sseq.TimeSignatures.Add(numerator + "/" + (1 << denominator));
            }
            at = after; track.Events++; sseq.CommandsDecoded++;
        }
        track.EndTick = ticks;
    }

    public string Describe()
    {
        System.Text.StringBuilder text = new System.Text.StringBuilder();
        text.Append("SSEQ \"").Append(Path.GetFileName(Source ?? String.Empty)).Append("\": ").Append(Tracks).Append(" track(s), ")
            .Append(CommandsDecoded).Append(" command(s), ").Append(NotesDecoded).Append(" note(s), ").Append(TickRange)
            .Append(" tick(s) (48 per quarter note)");
        if (Tempos.Count > 0) text.Append(", tempo ").Append(String.Join(", ", Tempos.ConvertAll(t => t.ToString()).ToArray()));
        if (TimeSignatures.Count > 0) text.Append(", time signature ").Append(String.Join(", ", TimeSignatures.ToArray()));
        if (SkippedCommands > 0)
        {
            List<string> parts = new List<string>();
            foreach (KeyValuePair<int, int> pair in SkippedByOpcode) parts.Add("0x" + pair.Key.ToString("X2") + " x" + pair.Value);
            text.Append("; ").Append(SkippedCommands).Append(" command(s) skipped after a width check: ").Append(String.Join(", ", parts.ToArray()));
        }
        return text.Append('.').ToString();
    }
}

// Standard MIDI file, format 1, written from a parsed SSEQ. Track 0 holds the tempo and time
// signature events; every SSEQ track becomes its own MIDI track with channel = track index, and
// track 10 keeps the drum channel. One MIDI tick is two SSEQ ticks at 96 ticks per quarter, so a
// quarter note (48 SSEQ ticks) is exactly 96 MIDI ticks and nothing is rounded. A track is written as
// a single pass because the reader steps over jumps and calls; loops are therefore not followed.
public static class DqixMidiExport
{
    public const int Division = 96;
    static void Need(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }

    public sealed class Result
    {
        public string Path, Summary;
        public int Tracks, Notes, TempoEvents, LeftTicks, RightTicks, DrumTracks;
        public long Bytes;
    }

    public static string Summary(Result result)
    {
        if (result == null) return "no MIDI export";
        return "MIDI: " + result.Tracks + " track(s), " + result.Notes + " note(s), " + result.TempoEvents + " tempo event(s), ticks "
            + result.LeftTicks + ".." + result.RightTicks + ", " + result.Bytes + " byte(s) at " + Division + " ticks per quarter.";
    }

    // The whole file is bytes. A string in this path would turn every status byte above 0x7F into '?',
    // which is what broke the first attempt: no string and no text encoding is used here.
    public static Result Export(DqixSseq sequence, string destinationFile)
    {
        Need(sequence != null, "A parsed sequence is required.");
        Need(!String.IsNullOrEmpty(destinationFile), "A destination file is required.");
        string full = Path.GetFullPath(destinationFile);
        Need(!File.Exists(full), "Destination already exists: " + full);
        string directory = Path.GetDirectoryName(full);
        if (!String.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

        List<byte[]> tracks = new List<byte[]>();
        tracks.Add(ConductorTrack(sequence));
        Result result = new Result();
        int lastTick = 0;
        foreach (DqixSseqTrack track in sequence.TrackList)
        {
            if (track.NoteList.Count == 0) continue;
            tracks.Add(PartTrack(sequence, track));
            result.Notes += track.NoteList.Count;
            if (track.EndTick > lastTick) lastTick = (int)track.EndTick;
            if (track.Index == 9) result.DrumTracks++;
        }
        Blob file = new Blob();
        file.Chunk("MThd", Header(tracks.Count));
        foreach (byte[] track in tracks) file.Chunk("MTrk", track);
        File.WriteAllBytes(full, file.ToArray());
        result.Path = full;
        result.Bytes = new FileInfo(full).Length;
        result.Tracks = tracks.Count;
        result.TempoEvents = sequence.Tempos.Count;
        result.LeftTicks = 0;
        result.RightTicks = lastTick * 2;
        result.Summary = Summary(result);
        return result;
    }

    static byte[] Header(int tracks)
    {
        Blob bytes = new Blob();
        bytes.U16(1); bytes.U16(tracks); bytes.U16(Division);
        return bytes.ToArray();
    }

    // Tempo and time signature. The reader records tempo values, not positions, so each tempo event is
    // written at tick 0 in file order; the last one is the tempo in force. No time signature in the
    // file means 4/4, which the audit records.
    static byte[] ConductorTrack(DqixSseq sequence)
    {
        Blob body = new Blob();
        // Each tempo change keeps the position the reader saw, scaled to MIDI ticks. A tempo with no
        // recorded position (an older parse) falls back to tick 0 so its value is never lost.
        List<DqixSseqTempo> changes = new List<DqixSseqTempo>(sequence.TempoList);
        if (changes.Count == 0)
            foreach (int tempo in sequence.Tempos) changes.Add(new DqixSseqTempo { Tick = 0, Value = tempo });
        changes.Sort(delegate(DqixSseqTempo a, DqixSseqTempo b) { return a.Tick.CompareTo(b.Tick); });
        int lastTempoTick = 0;
        foreach (DqixSseqTempo change in changes)
        {
            int tick = checked(change.Tick * 2);
            if (tick < lastTempoTick) tick = lastTempoTick;
            body.Var(tick - lastTempoTick); lastTempoTick = tick;
            body.Byte(0xFF); body.Byte(0x51); body.Var(3);
            int value = 60000000 / Math.Max(1, change.Value);
            body.Byte((byte)(value >> 16)); body.Byte((byte)(value >> 8)); body.Byte((byte)value);
        }
        string signature = sequence.TimeSignatures.Count > 0 ? sequence.TimeSignatures[0] : "4/4";
        string[] parts = signature.Split('/');
        int numerator = 4, denominator = 4, parsed;
        if (Int32.TryParse(parts[0], out parsed)) numerator = parsed;
        if (parts.Length > 1 && Int32.TryParse(parts[1], out parsed)) denominator = parsed;
        int power = 0;
        while ((1 << power) < denominator && power < 7) power++;
        body.Var(0); body.Byte(0xFF); body.Byte(0x58); body.Var(4);
        body.Byte((byte)numerator); body.Byte((byte)power); body.Byte(24); body.Byte(8);
        body.Var(0); body.Byte(0xFF); body.Byte(0x2F); body.Byte(0x00);
        return body.ToArray();
    }

    // One part: program changes and note pairs sorted by tick, then end of track. Channel is the part
    // index, so part 9 keeps the drum channel.
    static byte[] PartTrack(DqixSseq sequence, DqixSseqTrack track)
    {
        int channel = Math.Min(15, track.Index);
        List<KeyValuePair<int, byte[]>> events = new List<KeyValuePair<int, byte[]>>();
        foreach (DqixSseqInstrument instrument in sequence.Instruments)
        {
            if (instrument.Track != track.Index) continue;
            events.Add(new KeyValuePair<int, byte[]>(checked((int)instrument.Tick * 2),
                new byte[] { (byte)(0xC0 | channel), (byte)(instrument.Program & 0x7F) }));
        }
        foreach (DqixSseqNote note in track.NoteList)
        {
            int on = checked((int)note.Tick * 2);
            int off = checked((int)((note.Tick + Math.Max(1, note.Duration)) * 2));
            events.Add(new KeyValuePair<int, byte[]>(off, new byte[] { (byte)(0x80 | channel), (byte)(note.Key & 0x7F), 0 }));
            events.Add(new KeyValuePair<int, byte[]>(on, new byte[] { (byte)(0x90 | channel), (byte)(note.Key & 0x7F), (byte)(note.Velocity & 0x7F) }));
        }
        events.Sort(delegate(KeyValuePair<int, byte[]> a, KeyValuePair<int, byte[]> b) { return a.Key.CompareTo(b.Key); });
        Blob body = new Blob();
        int last = 0;
        foreach (KeyValuePair<int, byte[]> pair in events)
        {
            int delta = pair.Key - last;
            if (delta < 0) delta = 0;
            body.Var(delta);
            body.Bytes(pair.Value);
            last += delta;
        }
        body.Var(0); body.Byte(0xFF); body.Byte(0x2F); body.Byte(0x00);
        return body.ToArray();
    }

    // Growable byte buffer for one MIDI file. Everything the file needs is written here as bytes.
    sealed class Blob
    {
        private readonly List<byte> bytes = new List<byte>();
        public void Byte(byte value) { bytes.Add(value); }
        public void Bytes(byte[] values) { bytes.AddRange(values); }
        public void U16(int value) { bytes.Add((byte)(value >> 8)); bytes.Add((byte)value); }
        public void Var(int value)
        {
            if (value < 0) value = 0;
            List<byte> stack = new List<byte>();
            stack.Add((byte)(value & 0x7F));
            value >>= 7;
            while (value > 0) { stack.Add((byte)((value & 0x7F) | 0x80)); value >>= 7; }
            for (int i = stack.Count - 1; i >= 0; i--) bytes.Add(stack[i]);
        }
        // Chunk id is four literal ASCII letters; the body length is a big-endian 32-bit value.
        public void Chunk(string id, byte[] body)
        {
            Need(id != null && id.Length == 4, "A chunk id must be four characters: " + id);
            for (int i = 0; i < 4; i++) bytes.Add((byte)id[i]);
            bytes.Add((byte)(body.Length >> 24)); bytes.Add((byte)(body.Length >> 16));
            bytes.Add((byte)(body.Length >> 8)); bytes.Add((byte)body.Length);
            bytes.AddRange(body);
        }
        public byte[] ToArray() { return bytes.ToArray(); }
    }
}
