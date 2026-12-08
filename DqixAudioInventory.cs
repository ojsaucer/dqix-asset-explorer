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

// Aliases
public sealed class AudioInventory : DqixAudioInventory
{
    public AudioInventory() : base() { }
}

public sealed class AudioPreviewResult : DqixAudioPreviewResult
{
    public AudioPreviewResult() : base() { }
}
