using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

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
    // The session generation this call produced. A worker captures the generation before it starts
    // work and passes the value back here, so its status message can be dropped when a newer
    // selection or a Stop has happened in the meantime.
    public long Generation;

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
    private readonly object sync = new object();
    private DqixPcmDevice device;
    private bool disposed;
    private long generation;
    private int volume = 100, lastStartMs;
    private byte[] lastWav;

    public bool IsDisposed { get { lock (sync) return disposed; } }
    // True while a decoded WAV is playing; a selection change or Stop clears it, and a buffer that
    // reaches its end clears it as well.
    public bool IsPlaying { get { lock (sync) return device != null && !device.Paused && !device.Finished; } }
    public bool IsPaused { get { lock (sync) return device != null && device.Paused && !device.Finished; } }
    // One word for what the same device reports, whichever source produced the PCM.
    public string State { get { lock (sync) return device == null || device.Finished ? "idle" : device.Paused ? "paused" : "playing"; } }
    public int PositionMs { get { lock (sync) return device == null ? 0 : device.PositionMs; } }
    public int DurationMs { get { lock (sync) return device == null ? 0 : device.DurationMs; } }
    // Volume and repeat survive a stop or a seek: a new device inherits both.
    public int Volume
    {
        get { lock (sync) return volume; }
        set { lock (sync) { volume = Math.Max(0, Math.Min(100, value)); if (device != null) device.Volume = volume; } }
    }
    public bool Repeat { get; set; }
    public byte[] LastWav { get { lock (sync) return lastWav; } }
    public int LastStartMs { get { lock (sync) return lastStartMs; } }

    // A render that runs on a worker must not start audio after the user changed the selection or
    // pressed Stop. Every stop, selection change and accepted play increments this number, and a
    // queued render is refused unless its own number is still the current one.
    public long Generation { get { lock (sync) return generation; } }
    public long Invalidate()
    {
        lock (sync) { generation++; StopDevice(); return generation; }
    }

    // Bounded playback slice: uncompressed PCM WAV only. SoundPlayer.Play is
    // asynchronous, so it does not block the UI thread. Pause is deliberately
    // unsupported rather than simulated or silently mapped to stop.
    public DqixAudioPreviewResult PlayWav(byte[] data)
    {
        return PlayWavIfCurrent(data, -1);
    }

    // token -1 means "no queued work": the caller is on the thread that owns the decision. Any other
    // value is refused once a stop or a selection change has happened since it was captured.
    public DqixAudioPreviewResult PlayWavIfCurrent(byte[] data, long token)
    {
        return PlayWavAt(data, token, 0);
    }

    // Seek re-opens the same WAV at a new start point and bumps the generation first, so a queued
    // render from before the seek can never start playing over it.
    public DqixAudioPreviewResult Seek(int positionMs)
    {
        byte[] data;
        lock (sync) { data = lastWav; }
        if (data == null) return DqixAudioPreviewResult.Failure("nothing-to-seek", "Nothing has played yet; press Play first.");
        lock (sync) { generation++; StopDevice(); }
        return PlayWavAt(data, -1, Math.Max(0, positionMs));
    }

    public DqixAudioPreviewResult PlayWavAt(byte[] data, long token, int startMs)
    {
        if (data == null || IsDisposed) return DqixAudioPreviewResult.Failure("disposed", "Audio preview session is disposed.");
        DqixAudioPreviewResult validation = ValidatePcmWav(data);
        if (!validation.Success) return validation;
        lock (sync)
        {
            if (disposed) return DqixAudioPreviewResult.Failure("disposed", "Audio preview session is disposed.");
            if (token >= 0 && token != generation)
                return DqixAudioPreviewResult.Failure("superseded", "A newer selection or a Stop replaced this playback before it started.");
            try
            {
                StopDevice();
                string refusal;
                lastWav = data; lastStartMs = Math.Max(0, startMs);
                device = DqixPcmDevice.Open(data, Math.Max(0, startMs), volume, out refusal);
                if (device == null)
                    return DqixAudioPreviewResult.Failure("no-audio-device",
                        "Playback needs a Windows waveform-audio device: " + (refusal == null ? "the device could not be opened." : refusal)
                        + " The WAV itself is valid and the export paths do not need a device.");
                generation++;
                validation.Disposed = false;
                validation.Generation = generation;
                return validation;
            }
            catch (Exception ex)
            {
                StopDevice();
                return DqixAudioPreviewResult.Failure("playback-failure", ex.Message);
            }
        }
    }

    // Play, pause, resume and stop are one device and one buffer, so a decoded sample, a decoded stream
    // and a rendered sequence answer them in exactly the same way. Pause keeps the buffer and the
    // device: resume continues where the audio stopped instead of restarting it.
    public DqixAudioPreviewResult Pause()
    {
        lock (sync)
        {
            if (disposed) return DqixAudioPreviewResult.Failure("disposed", "Audio preview session is disposed.");
            if (device == null || device.Finished) return DqixAudioPreviewResult.Failure("not-playing", "Nothing is playing; press Play first.");
            if (device.Paused) return PausedResult();
            string refusal;
            if (!device.Pause(out refusal)) return DqixAudioPreviewResult.Failure("device-refused", "The audio device refused pause: " + refusal);
            return PausedResult();
        }
    }
    DqixAudioPreviewResult PausedResult()
    {
        DqixAudioPreviewResult result = DqixAudioPreviewResult.SuccessResult(0, 0, 0);
        result.Detail = "Paused at " + device.PositionMs + " ms; Resume continues from there.";
        result.Generation = generation;
        return result;
    }

    public DqixAudioPreviewResult Resume()
    {
        lock (sync)
        {
            if (disposed) return DqixAudioPreviewResult.Failure("disposed", "Audio preview session is disposed.");
            if (device == null || device.Finished) return DqixAudioPreviewResult.Failure("not-paused", "Nothing is paused; press Play first.");
            if (!device.Paused) return DqixAudioPreviewResult.Failure("not-paused", "This preview is already playing.");
            string refusal;
            if (!device.Resume(out refusal)) return DqixAudioPreviewResult.Failure("device-refused", "The audio device refused resume: " + refusal);
            DqixAudioPreviewResult result = DqixAudioPreviewResult.SuccessResult(0, 0, 0);
            result.Detail = "Resumed at " + device.PositionMs + " ms.";
            result.Generation = generation;
            return result;
        }
    }

    public void Stop()
    {
        lock (sync) { generation++; StopDevice(); }
    }
    void StopDevice()
    {
        if (device != null)
        {
            try { device.Dispose(); } catch (Exception) { }
            device = null;
        }
    }

    public void Dispose()
    {
        lock (sync)
        {
            if (disposed) return;
            generation++;
            StopDevice();
            disposed = true;
        }
    }

    public static DqixAudioPreviewResult ValidatePcmWav(byte[] data)
    {
        DqixWavInfo info = ReadWavInfo(data);
        if (info == null) return WavRefusal(data);
        return DqixAudioPreviewResult.SuccessResult(info.DurationMs, info.SampleRate, info.Channels);
    }

    // One walk of the RIFF chunk list, used by the validator and by the playback device, so the bytes
    // that are checked are the bytes that are played. Null means the input is not a PCM WAV this
    // slice accepts; WavRefusal names the reason in the same words as before.
    public static DqixWavInfo ReadWavInfo(byte[] data)
    {
        if (data == null || data.Length < 44) return null;
        if (!FourCc(data, 0, "RIFF") || !FourCc(data, 8, "WAVE")) return null;
        int offset = 12, format = -1, channels = 0, sampleRate = 0, bits = 0, dataBytes = -1, dataAt = -1;
        while (offset + 8 <= data.Length)
        {
            int size = ReadInt32(data, offset + 4);
            if (size < 0 || offset + 8L + size > data.Length) return null;
            if (FourCc(data, offset, "fmt "))
            {
                if (size < 16) return null;
                format = ReadUInt16(data, offset + 8);
                channels = ReadUInt16(data, offset + 10);
                sampleRate = ReadInt32(data, offset + 12);
                bits = ReadUInt16(data, offset + 22);
            }
            else if (FourCc(data, offset, "data")) { dataBytes = size; dataAt = offset + 8; }
            offset += 8 + size + (size & 1);
        }
        if (format != 1 || dataBytes < 0 || dataAt < 0) return null;
        if (channels < 1 || channels > 2 || sampleRate <= 0 || (bits != 8 && bits != 16)) return null;
        int bytesPerSecond = sampleRate * channels * (bits / 8);
        DqixWavInfo info = new DqixWavInfo();
        info.SampleRate = sampleRate; info.Channels = channels; info.Bits = bits;
        info.DataOffset = dataAt; info.DataLength = dataBytes;
        info.DurationMs = bytesPerSecond == 0 ? 0 : (int)Math.Min(Int32.MaxValue, (dataBytes * 1000L) / bytesPerSecond);
        return info;
    }

    // The same refusals, in the same words, from the one walk above.
    static DqixAudioPreviewResult WavRefusal(byte[] data)
    {
        if (data == null || data.Length == 0) return DqixAudioPreviewResult.Failure("missing-input", "Audio data is missing.");
        if (data.Length < 44) return DqixAudioPreviewResult.Failure("corrupt-input", "WAV data is too small.");
        if (!FourCc(data, 0, "RIFF") || !FourCc(data, 8, "WAVE"))
            return DqixAudioPreviewResult.Failure("unsupported-signature", "Only RIFF/WAVE input is supported by this playback slice.");
        int offset = 12, format = -1, bits = 0, hasData = 0;
        while (offset + 8 <= data.Length)
        {
            int size = ReadInt32(data, offset + 4);
            if (size < 0 || offset + 8L + size > data.Length)
                return DqixAudioPreviewResult.Failure("corrupt-input", "WAV chunk extends beyond the input.");
            if (FourCc(data, offset, "fmt "))
            {
                if (size < 16) return DqixAudioPreviewResult.Failure("corrupt-input", "WAV format chunk is too small.");
                format = ReadUInt16(data, offset + 8);
                bits = ReadUInt16(data, offset + 22);
            }
            else if (FourCc(data, offset, "data")) hasData = 1;
            offset += 8 + size + (size & 1);
        }
        if (format != 1) return DqixAudioPreviewResult.Failure("unsupported-format", "Only uncompressed PCM WAV is supported.");
        if (hasData == 0) return DqixAudioPreviewResult.Failure("corrupt-input", "WAV data chunk is missing.");
        return DqixAudioPreviewResult.Failure("unsupported-format", "PCM WAV must be mono/stereo and 8-bit or 16-bit.");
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

// The PCM layout of one WAV, read once by the validator and once by the playback device.
public sealed class DqixWavInfo
{
    public int SampleRate, Channels, Bits, DataOffset, DataLength, DurationMs;
}

// One Windows waveform-audio output device fed one buffer. Play, pause, resume and stop all act on
// that one device, so a decoded sample, a decoded stream and a rendered sequence answer them the
// same way; nothing here decodes or mixes, it hands PCM to the system mixer. A device that cannot be
// opened names the winmm code, so a machine without sound says so instead of playing silence.
internal sealed class DqixPcmDevice : IDisposable
{
    const int WaveMapper = -1;
    const uint HeaderDone = 0x00000001;
    const uint TimeMilliseconds = 0x00000001;

    [StructLayout(LayoutKind.Sequential)]
    struct WaveFormatEx
    {
        public ushort FormatTag, Channels;
        public uint SamplesPerSecond, AverageBytesPerSecond;
        public ushort BlockAlign, BitsPerSample, ExtraSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct WaveHeader
    {
        public IntPtr Data;
        public uint Length, BytesRecorded;
        public IntPtr User;
        public uint Flags, Loops;
        public IntPtr Next, Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MmTime
    {
        public uint Type, Value, High;
    }

    [DllImport("winmm.dll")] static extern int waveOutOpen(out IntPtr device, int mapper, ref WaveFormatEx format, IntPtr callback, IntPtr instance, int flags);
    [DllImport("winmm.dll")] static extern int waveOutPrepareHeader(IntPtr device, IntPtr header, int size);
    [DllImport("winmm.dll")] static extern int waveOutUnprepareHeader(IntPtr device, IntPtr header, int size);
    [DllImport("winmm.dll")] static extern int waveOutWrite(IntPtr device, IntPtr header, int size);
    [DllImport("winmm.dll")] static extern int waveOutPause(IntPtr device);
    [DllImport("winmm.dll")] static extern int waveOutRestart(IntPtr device);
    [DllImport("winmm.dll")] static extern int waveOutReset(IntPtr device);
    [DllImport("winmm.dll")] static extern int waveOutClose(IntPtr device);
    [DllImport("winmm.dll")] static extern int waveOutGetPosition(IntPtr device, ref MmTime time, int size);
    [DllImport("winmm.dll")] static extern int waveOutSetVolume(IntPtr device, uint volume);

    static readonly int HeaderSize = Marshal.SizeOf(typeof(WaveHeader));

    readonly object sync = new object();
    IntPtr device, buffer, header;
    bool prepared;
    int sampleRate = 1, blockAlign = 2, durationMs, volume = 100;
    volatile bool paused, finished, closed;

    public bool Paused { get { return paused; } }
    public bool Finished { get { return finished; } }
    public int DurationMs { get { return durationMs; } }
    // 0 to 100. Applied to the device that is open now and to the next one, so a slider move is heard
    // at once and stays in force across a seek.
    public int Volume
    {
        get { return volume; }
        set
        {
            volume = Math.Max(0, Math.Min(100, value));
            lock (sync)
            {
                if (device == IntPtr.Zero) return;
                uint level = (uint)(volume * 0xFFFF / 100);
                waveOutSetVolume(device, level | (level << 16));
            }
        }
    }

    // The driver answers in the unit it supports, not always the one that was asked for, so the unit
    // it reports is converted here instead of being printed as if it were milliseconds. Measured on
    // this machine: a TIME_MS request comes back as TIME_BYTES for a WAVE_MAPPER device.
    public int PositionMs
    {
        get
        {
            lock (sync)
            {
                if (device == IntPtr.Zero) return 0;
                MmTime time = new MmTime();
                time.Type = TimeMilliseconds;
                if (waveOutGetPosition(device, ref time, Marshal.SizeOf(typeof(MmTime))) != 0) return 0;
                long microseconds;
                if (time.Type == 1) microseconds = time.Value * 1000L;
                else if (time.Type == 0) microseconds = time.Value * 1000000L / Math.Max(1, sampleRate);
                else if (time.Type == 4) microseconds = time.Value * 1000000L / Math.Max(1, sampleRate * blockAlign);
                else return 0;
                return (int)Math.Min(Int32.MaxValue, microseconds / 1000L);
            }
        }
    }

    // The device is opened, its buffer written and the buffer started here. Null means no device;
    // refusal names the call and the winmm code.
    public static DqixPcmDevice Open(byte[] wav, out string refusal)
    {
        return Open(wav, 0, 100, out refusal);
    }

    // startMs skips whole frames from the front of the WAV data, so a seek starts the device at the
    // sample the user asked for instead of replaying the file and hoping for timing.
    public static DqixPcmDevice Open(byte[] wav, int startMs, int volumePercent, out string refusal)
    {
        refusal = null;
        DqixWavInfo info = DqixAudioPreviewSession.ReadWavInfo(wav);
        if (info == null) { refusal = "the WAV header could not be read."; return null; }
        DqixPcmDevice opened = new DqixPcmDevice();
        WaveFormatEx format = new WaveFormatEx();
        format.FormatTag = 1;
        format.Channels = (ushort)info.Channels;
        format.SamplesPerSecond = (uint)info.SampleRate;
        format.AverageBytesPerSecond = (uint)(info.SampleRate * info.Channels * info.Bits / 8);
        format.BlockAlign = (ushort)(info.Channels * info.Bits / 8);
        format.BitsPerSample = (ushort)info.Bits;
        IntPtr handle;
        int status = waveOutOpen(out handle, WaveMapper, ref format, IntPtr.Zero, IntPtr.Zero, 0);
        if (status != 0) { refusal = Describe("waveOutOpen", status); return null; }
        opened.device = handle;
        opened.sampleRate = info.SampleRate;
        opened.blockAlign = Math.Max(1, info.Channels * info.Bits / 8);
        int bytesPerSecond = info.SampleRate * info.Channels * info.Bits / 8;
        opened.durationMs = bytesPerSecond <= 0 ? 0 : (int)((long)info.DataLength * 1000L / bytesPerSecond);
        long skip = 0;
        if (startMs > 0 && bytesPerSecond > 0)
        {
            skip = (long)startMs * bytesPerSecond / 1000L;
            skip -= skip % opened.blockAlign;
            if (skip > info.DataLength) skip = info.DataLength;
        }
        int remaining = (int)(info.DataLength - skip);
        opened.buffer = Marshal.AllocHGlobal(remaining);
        Marshal.Copy(wav, info.DataOffset + (int)skip, opened.buffer, remaining);
        opened.header = Marshal.AllocHGlobal(HeaderSize);
        WaveHeader block = new WaveHeader();
        block.Data = opened.buffer;
        block.Length = (uint)remaining;
        Marshal.StructureToPtr(block, opened.header, false);
        status = waveOutPrepareHeader(handle, opened.header, HeaderSize);
        if (status != 0)
        {
            refusal = Describe("waveOutPrepareHeader", status);
            opened.Dispose();
            return null;
        }
        opened.prepared = true;
        opened.Volume = volumePercent;
        status = waveOutWrite(handle, opened.header, HeaderSize);
        if (status != 0)
        {
            refusal = Describe("waveOutWrite", status);
            opened.Dispose();
            return null;
        }
        // The driver sets the done flag when the buffer has played out. One small thread watches it, so
        // IsPlaying turns false by itself and no device is left open behind a finished preview.
        Thread watch = new Thread(new ThreadStart(opened.Watch));
        watch.IsBackground = true;
        watch.Name = "dqix-audio-device";
        watch.Start();
        return opened;
    }

    void Watch()
    {
        while (!closed)
        {
            Thread.Sleep(40);
            if (closed || paused) continue;
            lock (sync)
            {
                if (closed || header == IntPtr.Zero) return;
                WaveHeader state = (WaveHeader)Marshal.PtrToStructure(header, typeof(WaveHeader));
                if ((state.Flags & HeaderDone) != 0) { finished = true; return; }
            }
        }
    }

    public bool Pause(out string refusal)
    {
        refusal = null;
        lock (sync)
        {
            if (closed || device == IntPtr.Zero) { refusal = "the device is closed."; return false; }
            int status = waveOutPause(device);
            if (status != 0) { refusal = Describe("waveOutPause", status); return false; }
            paused = true;
            return true;
        }
    }

    public bool Resume(out string refusal)
    {
        refusal = null;
        lock (sync)
        {
            if (closed || device == IntPtr.Zero) { refusal = "the device is closed."; return false; }
            int status = waveOutRestart(device);
            if (status != 0) { refusal = Describe("waveOutRestart", status); return false; }
            paused = false;
            return true;
        }
    }

    // Reset stops the buffer where it is, then the header is unprepared and the device closed. The
    // order matters: a header freed while the driver still holds it is a crash, not a leak.
    public void Stop()
    {
        lock (sync)
        {
            if (closed) return;
            closed = true;
            finished = true;
            paused = false;
            if (device != IntPtr.Zero)
            {
                try { waveOutReset(device); } catch (Exception) { }
                if (prepared) { try { waveOutUnprepareHeader(device, header, HeaderSize); } catch (Exception) { } }
                prepared = false;
                try { waveOutClose(device); } catch (Exception) { }
                device = IntPtr.Zero;
            }
            if (header != IntPtr.Zero) { try { Marshal.FreeHGlobal(header); } catch (Exception) { } header = IntPtr.Zero; }
            if (buffer != IntPtr.Zero) { try { Marshal.FreeHGlobal(buffer); } catch (Exception) { } buffer = IntPtr.Zero; }
        }
    }

    public void Dispose() { Stop(); }

    static string Describe(string call, int status)
    {
        string text;
        if (status == 2) text = "invalid device id";
        else if (status == 3) text = "the device is not enabled";
        else if (status == 4) text = "the device is already allocated";
        else if (status == 5) text = "invalid device handle";
        else if (status == 6) text = "no audio device is installed or enabled";
        else if (status == 7) text = "out of memory";
        else if (status == 8) text = "the device does not support this call";
        else if (status == 11) text = "the device is in use by another handle";
        else if (status == 32) text = "the device does not support this sample format";
        else if (status == 33) text = "the buffer is still playing";
        else text = "unrecognised winmm status";
        return call + " returned " + status + " (" + text + ").";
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
// One file inside an SDAT, by its FAT record. It is what the inventory lists when it can name the
// bytes but not their record layout, which is the case for the SSBR bank archive today.
public sealed class DqixSdatRawFile
{
    public int Index, Offset, Size;
    public string Kind = "";
    public byte[] Bytes;
    public string Describe()
    {
        return Kind + " FAT #" + Index + ": " + Size + " byte(s), not decoded";
    }
}

// The SSBR bank archive. No SSBR file exists in this game's three SDATs (measured: 0 of 186, 561 and
// 967 FAT records) and no published layout describes its records, so nothing in it is claimed.
public static class DqixSsbr
{
    public static string Describe(byte[] bytes)
    {
        int size = bytes == null ? 0 : bytes.Length;
        return "SSBR bank archive: " + size + " byte(s). Its record table is not decoded: no proven layout exists for it, "
            + "so no bank, instrument or sample is claimed here, and the stored bytes are kept for export unchanged.";
    }
}

public sealed class DqixSdatArchive
{
    public string Source;
    public int Bytes, Sequences, SequenceArchives, Banks, WaveArchives;
    // Every FAT record counted by its four-byte stamp, so the file kinds are measured and not assumed.
    public string FileKinds = "";
    public int SsbrFiles;
    public readonly List<DqixSdatRawFile> SsbrList = new List<DqixSdatRawFile>();
    public readonly List<DqixSdatSample> Samples = new List<DqixSdatSample>();
    public readonly List<DqixSdatStream> Streams = new List<DqixSdatStream>();
    public string Describe()
    {
        return "SDAT: " + Sequences + " sequence(s), " + SequenceArchives + " sequence archive(s), " + Banks + " bank(s), "
            + WaveArchives + " wave archive(s) with " + Samples.Count + " sample(s), " + Streams.Count + " stream(s)."
            + (FileKinds.Length > 0 ? " File kinds: " + FileKinds + "." : "")
            + (SsbrFiles > 0 ? " " + SsbrFiles + " SSBR bank archive(s) are listed, not decoded." : " No SSBR bank archive.");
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
        // The file kinds are counted from the FAT itself. A signature the reader does not decode (SSBR)
        // is still listed with its size, so a file that exists is never silent about itself.
        SortedDictionary<string, int> kinds = new SortedDictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < fatCount; i++)
        {
            string stamp = fileSize[i] >= 4 ? Stamp(bytes, fileOffset[i]) : "";
            if (!kinds.ContainsKey(stamp)) kinds[stamp] = 0;
            kinds[stamp]++;
            if (stamp == "SSBR" && archive.SsbrList.Count < 4096)
            {
                archive.SsbrList.Add(new DqixSdatRawFile { Index = i, Offset = fileOffset[i], Size = fileSize[i], Kind = stamp, Bytes = bytes });
                archive.SsbrFiles++;
            }
        }
        StringBuilder kindText = new StringBuilder();
        foreach (KeyValuePair<string, int> pair in kinds)
        {
            if (kindText.Length > 0) kindText.Append(", ");
            kindText.Append(pair.Key.Length == 0 ? "empty" : pair.Key).Append(' ').Append(pair.Value);
        }
        archive.FileKinds = kindText.ToString();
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
            // A bank names its SWAR by the wave-archive list index, not by a running count, so the
            // sample keeps the list position (retail files keep a leading unused row at index 0).
            ReadWaveArchive(bytes, fileOffset[id], i, archive);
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
        // The FAT record size is the whole STRM file: native export copies that span from Offset,
        // and DecodeStream bounds the stream data to it.
        stream.Size = fatSize;
        Need(stream.Channels >= 1 && stream.Channels <= 2, "SDAT: stream " + index + " declares " + stream.Channels + " channels.");
        Need(stream.Rate >= 1 && stream.Rate <= 48000, "SDAT: stream " + index + " declares " + stream.Rate + " Hz.");
        Need(stream.NumSamples >= 0 && stream.DataOffset > 0, "SDAT: stream " + index + " has no sample data.");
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
        byte[] wav = ToWavPlain(samples, channels, sampleRate);
        return wav;
    }

    // The same header and samples, then one RIFF LIST/INFO block after the data chunk. A sequence
    // render states what it is, how long it is and which limit applies inside its own bytes, so a file
    // that leaves the app still carries the statement. The data chunk stays first, so a reader that
    // only looks at the 44-byte header still works.
    public static byte[] ToWavWithInfo(short[] samples, int channels, int sampleRate, string[] lines)
    {
        byte[] plain = ToWavPlain(samples, channels, sampleRate);
        if (lines == null || lines.Length == 0) return plain;
        List<string> clean = new List<string>();
        foreach (string line in lines) if (!String.IsNullOrEmpty(line)) clean.Add(line);
        if (clean.Count == 0) return plain;
        byte[] comment = Encoding.ASCII.GetBytes(String.Join(" | ", clean.ToArray()));
        byte[] software = Encoding.ASCII.GetBytes("DQIX Asset Explorer");
        int listSize = 4 + 8 + comment.Length + (comment.Length & 1) + 8 + software.Length + (software.Length & 1);
        byte[] wav = new byte[plain.Length + 8 + listSize];
        Array.Copy(plain, 0, wav, 0, plain.Length);
        int at = plain.Length;
        Array.Copy(new byte[] { (byte)'L', (byte)'I', (byte)'S', (byte)'T' }, 0, wav, at, 4); at += 4;
        Put32(wav, at, listSize); at += 4;
        Array.Copy(new byte[] { (byte)'I', (byte)'N', (byte)'F', (byte)'O' }, 0, wav, at, 4); at += 4;
        at = InfoField(wav, at, "ICMT", comment);
        at = InfoField(wav, at, "ISFT", software);
        Put32(wav, 4, wav.Length - 8);
        return wav;
    }

    static int InfoField(byte[] wav, int at, string id, byte[] body)
    {
        for (int i = 0; i < 4; i++) wav[at + i] = (byte)id[i];
        Put32(wav, at + 4, body.Length);
        Array.Copy(body, 0, wav, at + 8, body.Length);
        int next = at + 8 + body.Length;
        if ((body.Length & 1) != 0) wav[next] = 0;
        return next + (body.Length & 1);
    }

    static byte[] ToWavPlain(short[] samples, int channels, int sampleRate)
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

// One control event (opcode 0xC0..0xDF) at the tick the reader saw it. The raw operand byte is kept
// unchanged; the MIDI writer maps only opcodes whose meaning is recorded from the reference converter.
public sealed class DqixSseqControl
{
    public int Track, Opcode, Value;
    public long Tick;
}

public sealed class DqixSseqTrack
{
    public int Index, OpenedAt;
    public long EndTick;
    public int Events, Notes, Skipped;
    public readonly List<DqixSseqNote> NoteList = new List<DqixSseqNote>();
}

// One sequence inside an SSAR. The archive's DATA block holds a 12-byte record per sequence: an
// offset into the shared command area, the bank it plays through, and three levels. A record that is
// all zero, or that starts with 0xFFFFFFFF, is a hole and not a sequence.
public sealed class DqixSseqArchiveEntry
{
    public int Index, Start, End, Bank, Volume, ChannelPriority, PlayerPriority, Player;
    public bool Used;
    public int Length { get { return Used ? Math.Max(0, End - Start) : 0; } }
    public string Describe()
    {
        if (!Used) return "SE " + Index + ": unused record";
        return "SE " + Index + ": " + Length + " byte(s) of commands, bank " + Bank + ", volume " + Volume
            + ", channel priority " + ChannelPriority + ", player priority " + PlayerPriority + ", player " + Player;
    }
}

// A sound-effect sequence archive. Every entry shares one command area, so an entry is a start offset
// plus the length that the next used entry (or the end of the archive) gives it.
public sealed class DqixSseqArchive
{
    public const int MaxBytes = 4194304;
    public const int MaxEntries = 4096;
    public string Source;
    public int FileId, Size, CommandOffset, DeclaredCount, Holes;
    public byte[] Bytes;
    public readonly List<DqixSseqArchiveEntry> EntryList = new List<DqixSseqArchiveEntry>();

    public int UsedCount
    {
        get { int used = 0; foreach (DqixSseqArchiveEntry entry in EntryList) if (entry.Used) used++; return used; }
    }

    public string Describe()
    {
        return "SSAR: " + DeclaredCount + " record(s), " + UsedCount + " used, " + Holes + " hole(s), "
            + "command area at " + CommandOffset + " of " + Size + " byte(s)";
    }

    static void Need(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
    static uint U32(byte[] b, int p) { return (uint)(b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24); }
    static int U16(byte[] b, int p) { return b[p] | b[p + 1] << 8; }

    // The archive index selects an INFO SEQARC row, whose file id indexes the FAT. The row's own second
    // word is left alone: the per-entry records below are what name a bank.
    public static DqixSseqArchive Read(byte[] sdat, int archiveIndex, string source)
    {
        Need(sdat != null && sdat.Length > 0x30, "SDAT is too small to hold a sequence archive list.");
        Need(System.Text.Encoding.ASCII.GetString(sdat, 0, 4) == "SDAT", "Not an SDAT file: " + source);
        int[] ids = DqixSdatIndex.ListFileIds(sdat, 1);
        Need(ids.Length > 0, "SDAT declares no sequence archive list.");
        Need(archiveIndex >= 0 && archiveIndex < ids.Length, "Sequence archive index " + archiveIndex + " is outside 0.." + (ids.Length - 1) + ".");
        Need(ids[archiveIndex] >= 0, "Sequence archive " + archiveIndex + " is an unused list entry.");
        int offset, size;
        DqixSdatIndex.Record(sdat, ids[archiveIndex], out offset, out size);
        Need(size > 0 && offset >= 0 && offset + size <= sdat.Length, "Sequence archive " + archiveIndex + " has a FAT record outside the file.");
        byte[] bytes = new byte[size];
        Array.Copy(sdat, offset, bytes, 0, size);
        DqixSseqArchive archive = Parse(bytes, source + " SEQARC" + archiveIndex);
        archive.FileId = ids[archiveIndex];
        return archive;
    }

    public static DqixSseqArchive Parse(byte[] bytes, string source)
    {
        Need(bytes != null && bytes.Length >= 0x20, "SSAR is too small: " + (bytes == null ? 0 : bytes.Length) + " bytes.");
        Need(bytes.Length <= MaxBytes, "SSAR size " + bytes.Length + " exceeds " + MaxBytes + " bytes.");
        Need(System.Text.Encoding.ASCII.GetString(bytes, 0, 4) == "SSAR", "Not an SSAR file: " + source);
        Need(System.Text.Encoding.ASCII.GetString(bytes, 0x10, 4) == "DATA", "SSAR has no DATA block: " + source);
        DqixSseqArchive archive = new DqixSseqArchive();
        archive.Source = source; archive.Bytes = bytes; archive.Size = bytes.Length;
        archive.CommandOffset = (int)U32(bytes, 0x18);
        archive.DeclaredCount = (int)U32(bytes, 0x1C);
        // The command area follows the record table, so every record must fit before it.
        Need(archive.CommandOffset >= 0x20 && archive.CommandOffset <= bytes.Length,
            "SSAR command offset " + archive.CommandOffset + " is outside the file.");
        Need(archive.DeclaredCount >= 0 && archive.DeclaredCount <= MaxEntries,
            "SSAR declares " + archive.DeclaredCount + " records, above the " + MaxEntries + " limit.");
        Need(0x20L + (long)archive.DeclaredCount * 12 <= archive.CommandOffset,
            "SSAR record table of " + archive.DeclaredCount + " record(s) does not fit before the command area at " + archive.CommandOffset + ".");
        for (int index = 0; index < archive.DeclaredCount; index++)
        {
            int at = 0x20 + index * 12;
            uint relative = U32(bytes, at);
            DqixSseqArchiveEntry entry = new DqixSseqArchiveEntry();
            entry.Index = index;
            entry.Bank = U16(bytes, at + 4);
            entry.Volume = bytes[at + 6];
            entry.ChannelPriority = bytes[at + 7];
            entry.PlayerPriority = bytes[at + 8];
            entry.Player = bytes[at + 9];
            bool blank = relative == 0xFFFFFFFFu
                || (relative == 0 && entry.Bank == 0 && entry.Volume == 0 && entry.ChannelPriority == 0
                    && entry.PlayerPriority == 0 && entry.Player == 0);
            long start = archive.CommandOffset + (long)relative;
            entry.Used = !blank && relative != 0xFFFFFFFFu && start >= archive.CommandOffset && start <= bytes.Length;
            entry.Start = entry.Used ? (int)start : 0;
            entry.End = archive.Size;
            archive.EntryList.Add(entry);
        }
        // An entry ends where the next used entry starts, so a sequence can never read its neighbour.
        List<int> starts = new List<int>();
        foreach (DqixSseqArchiveEntry entry in archive.EntryList) if (entry.Used) starts.Add(entry.Start);
        starts.Sort();
        foreach (DqixSseqArchiveEntry entry in archive.EntryList)
        {
            if (!entry.Used) { archive.Holes++; continue; }
            int next = archive.Size;
            foreach (int start in starts) if (start > entry.Start) { next = start; break; }
            entry.End = next;
        }
        return archive;
    }

    // The commands from one entry to the end of the archive: the range an entry may jump into.
    public byte[] CommandBytes(int entryIndex)
    {
        DqixSseqArchiveEntry entry = Entry(entryIndex);
        byte[] range = new byte[Bytes.Length - entry.Start];
        Array.Copy(Bytes, entry.Start, range, 0, range.Length);
        return range;
    }

    DqixSseqArchiveEntry Entry(int entryIndex)
    {
        if (entryIndex < 0 || entryIndex >= EntryList.Count)
            throw new ArgumentOutOfRangeException("entryIndex", "No SE record " + entryIndex + " of " + EntryList.Count + ".");
        DqixSseqArchiveEntry entry = EntryList[entryIndex];
        if (!entry.Used) throw new InvalidDataException("SE " + entryIndex + " of " + Source + " is an unused record.");
        return entry;
    }

    // The stored bytes of one entry and nothing else: what a native export writes.
    public byte[] EntryBytes(int entryIndex)
    {
        if (entryIndex < 0 || entryIndex >= EntryList.Count)
            throw new ArgumentOutOfRangeException("entryIndex", "No SE record " + entryIndex + " of " + EntryList.Count + ".");
        DqixSseqArchiveEntry entry = EntryList[entryIndex];
        if (!entry.Used) throw new InvalidDataException("SE " + entryIndex + " of " + Source + " is an unused record.");
        byte[] slice = new byte[entry.Length];
        Array.Copy(Bytes, entry.Start, slice, 0, slice.Length);
        return slice;
    }
}

public sealed class DqixSseq
{
    public const int MaxBytes = 4194304;
    // The bank an archived sequence plays through, or -1 for a plain SSEQ whose record names it.
    public int Bank = -1;
    // Bounded control flow: a call returns to the byte after it (stack depth 8), and a jump is
    // followed once per target. A target that reaches the pass limit is stepped over, so the walk
    // always ends; the step and tick budgets stop a malformed file as well.
    public const int MaxCallDepth = 8;
    public const int MaxLoopPasses = 1;
    public const int MaxTrackSteps = 300000;
    public const long MaxTrackTicks = 200000;
    public string Source;
    public int Tracks, CommandsDecoded, NotesDecoded, SkippedCommands, Jumps, Calls;
    // A count of raw opcode 0x00 bytes seen as commands, so a corpus can say whether that opcode exists.
    public int ZeroOpcodeCount;
    // Counts of control-flow instructions actually followed, and whether a loop was left after its
    // bounded number of passes. Nothing is repeated forever: one extra pass is the limit.
    public int JumpsFollowed, CallsFollowed, Returns;
    // A shared-area track is one opened outside the entry's own record. Its notes are reported here as a
    // diagnostic and are never part of an export.
    public int SharedAreaTracks, SharedAreaNotes;
    public bool LoopBoundReached;
    public long TickRange;
    public readonly List<DqixSseqTrack> TrackList = new List<DqixSseqTrack>();
    public readonly List<int> Tempos = new List<int>();
    // The reader sees each 0xE1 at a known tick, so the position is recorded next to the value.
    public readonly List<DqixSseqTempo> TempoList = new List<DqixSseqTempo>();
    public readonly List<string> TimeSignatures = new List<string>();
    public readonly List<DqixSseqInstrument> Instruments = new List<DqixSseqInstrument>();
    public readonly List<DqixSseqControl> ControlList = new List<DqixSseqControl>();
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
        // The sequence list is a record table: its rows are offsets to 12-byte entries that start with
        // the FAT file id. The row itself is not the file id (GBATEK SDAT INFO lists).
        int[] ids = DqixSdatIndex.ListFileIds(sdat, 0);
        Need(ids.Length > 0, "SDAT declares no sequence list.");
        Need(sequenceIndex >= 0 && sequenceIndex < ids.Length, "Sequence index " + sequenceIndex + " is outside 0.." + (ids.Length - 1) + ".");
        Need(ids[sequenceIndex] >= 0, "Sequence " + sequenceIndex + " is an unused list entry.");
        int offset, size;
        DqixSdatIndex.Record(sdat, ids[sequenceIndex], out offset, out size);
        byte[] bytes = new byte[size];
        Array.Copy(sdat, offset, bytes, 0, size);
        return Read(bytes, source + "#" + sequenceIndex);
    }

    // An archived sequence starts at its record's offset and may jump forward into the rest of the same
    // command area, which is how several effects share one sub-sequence. Measured on this ROM: reading
    // only the entry's own bytes loses 428 of 819 (se_norm) and 504 of 1,081 (se_btl) entries' notes,
    // while reading to the end of the archive loses none and adds no skipped command per note. So the
    // walk runs from the entry start to the end of the archive, and its own length is used only for the
    // native export.
    public static DqixSseq ReadSdatArchiveSequence(byte[] sdat, int archiveIndex, int entryIndex, string source)
    {
        return ReadArchiveEntry(DqixSseqArchive.Read(sdat, archiveIndex, source), entryIndex, source);
    }

    // The default is entry-bounded: a stream that runs on stops at its own record, while a track or jump
    // target outside it is still followed. The shared-area variant is a diagnostic mode only.
    public static DqixSseq ReadArchiveEntry(DqixSseqArchive archive, int entryIndex, string source)
    {
        return ReadArchiveEntry(archive, entryIndex, source, false);
    }

    public static DqixSseq ReadArchiveEntry(DqixSseqArchive archive, int entryIndex, string source, bool followSharedArea)
    {
        if (archive == null) throw new InvalidDataException("No sequence archive was read: " + source);
        if (entryIndex < 0 || entryIndex >= archive.EntryList.Count)
            throw new ArgumentOutOfRangeException("entryIndex", "No SE record " + entryIndex + " of " + archive.EntryList.Count + ".");
        DqixSseqArchiveEntry entry = archive.EntryList[entryIndex];
        // An all-ones record is a hole, not a sequence. Refuse it by name here as well, so a caller
        // that reads an entry directly cannot turn a hole into a silent zero-length sequence.
        if (!entry.Used) throw new InvalidDataException("SE " + entryIndex + " of " + archive.Source + " is an unused record.");
        DqixSseq sseq = Parse(archive.Bytes, entry.Start, archive.CommandOffset, entry.End, source + " SE" + entryIndex, followSharedArea);
        sseq.Bank = archive.EntryList[entryIndex].Bank;
        return sseq;
    }

    static bool LegalOpcode(int opcode)
    {
        if (opcode >= 0x00 && opcode <= 0x81) return true;
        if (opcode == 0x93 || opcode == 0x94 || opcode == 0x95 || opcode == 0xE0 || opcode == 0xE1 || opcode == 0xE7) return true;
        if (opcode >= 0xC0 && opcode <= 0xDF) return true;
        // 0xFD is the return from a call, so a tempo or time signature may legally be followed by one.
        if (opcode == 0xFD || opcode == 0xFE || opcode == 0xFF) return true;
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

        return Parse(bytes, dataStart, dataStart, bytes.Length, source);
    }

    static DqixSseq Parse(byte[] bytes, int dataStart, string source)
    {
        return Parse(bytes, dataStart, dataStart, bytes.Length, source);
    }

    // One event stream, walked from the offset that holds track 0. A standalone SSEQ passes its DATA
    // offset and its whole file as the end. An SSAR entry passes the start of the shared command area
    // and the end of its own record, so a stream that simply runs on stops at its own boundary, while a
    // stream that jumps or opens a track outside it follows that target inside the same archive. That
    // is how the two readings the retail files need are kept apart: no bleed from falling through, and
    // no lost shared sub-sequence.
    static DqixSseq Parse(byte[] bytes, int dataStart, int end, string source)
    {
        return Parse(bytes, dataStart, dataStart, end, source);
    }

    // startBase is where track 0 begins. dataBase is where a track, jump or call offset counts from.
    // A standalone SSEQ has one DATA section, so both are its DATA offset. An SSAR entry begins at its
    // own record but its offsets count from the shared command area, so the two differ.
    static DqixSseq Parse(byte[] bytes, int startBase, int dataBase, int end, string source)
    {
        return Parse(bytes, startBase, dataBase, end, source, false);
    }

    static DqixSseq Parse(byte[] bytes, int startBase, int dataBase, int end, string source, bool followSharedArea)
    {
        DqixSseq sseq = new DqixSseq { Source = source };
        Queue<int[]> opened = new Queue<int[]>();
        Dictionary<int, int> starts = new Dictionary<int, int> { { 0, startBase } };
        int guard = 0;
        while (starts.Count > 0 && guard++ < 64)
        {
            int index = -1, start = -1;
            foreach (KeyValuePair<int, int> pair in starts) { index = pair.Key; start = pair.Value; break; }
            starts.Remove(index);
            DqixSseqTrack track = new DqixSseqTrack { Index = index, OpenedAt = start };
            bool shared = start >= end;
            if (shared) sseq.SharedAreaTracks++;
            DecodeTrack(bytes, dataBase, start, end, track, opened, sseq, followSharedArea);
            if (shared) sseq.SharedAreaNotes += track.Notes;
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
            value = (value << 7) | (b & 0x7F);
            if ((b & 0x80) == 0) return value;
            if (value > 0x0FFFFFFF) throw new InvalidDataException("SSEQ variable-length operand exceeds four bytes.");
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
    static void DecodeTrack(byte[] bytes, int dataStart, int start, int end, DqixSseqTrack track, Queue<int[]> opened, DqixSseq sseq, bool followSharedArea)
    {
        if (start < dataStart || start >= bytes.Length) { Skip(sseq, track, -1); return; }
        // A track opened outside the entry is a followed target with its own region, so its stream is
        // read to the end of the area. Every stream that starts inside the entry stops at its boundary,
        // and a straight run-on can never reach a neighbour's bytes.
        int limit = start >= end ? bytes.Length : end;
        int at = start;
        long ticks = 0;
        int lastNote = -1;
        // Control flow is followed, not stepped over: a call pushes where it came from and a jump is
        // taken once per target. Both are bounded, so no file can make this walk run without an end.
        List<int> callStack = new List<int>();
        Dictionary<int, int> jumpPasses = new Dictionary<int, int>();
        int steps = 0;
        while (at < limit)
        {
            if (++steps > MaxTrackSteps || ticks > MaxTrackTicks) { sseq.LoopBoundReached = true; Skip(sseq, track, -2); break; }
            int opcode = bytes[at];
            if (opcode == 0x00) sseq.ZeroOpcodeCount++;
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
                // The target is still followed, but only the diagnostic mode lets it widen this stream's
                // own limit; the bounded walk keeps stopping at the record boundary.
                if (followSharedArea && target >= limit) limit = bytes.Length;
                opened.Enqueue(new int[] { index, target });
                at += 5; track.Events++; sseq.CommandsDecoded++; continue;
            }
            // 0xE0 ends a track. 0xFD returns from a call when one is open; with no open call it ends
            // the event stream, which is how every retail file ends its outermost track.
            if (opcode == 0xE0) { track.Events++; sseq.CommandsDecoded++; at++; break; }
            if (opcode == 0xFD)
            {
                track.Events++; sseq.CommandsDecoded++;
                if (callStack.Count == 0) { at++; break; }
                int resume = callStack[callStack.Count - 1];
                callStack.RemoveAt(callStack.Count - 1);
                sseq.Returns++;
                at = resume; continue;
            }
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
                // Jump and call carry a 24-bit target inside this same DATA block. Following them is
                // what makes the note list the notes the game plays: an intro held in a call, or a
                // loop body, was invisible while they were stepped over.
                if (at + 4 > bytes.Length) { Skip(sseq, track, opcode); break; }
                // Unlike 0x93, jump and call carry no index byte: the 24-bit target follows the opcode.
                int offset = bytes[at + 1] | bytes[at + 2] << 8 | bytes[at + 3] << 16;
                int target = dataStart + offset;
                if (target < dataStart || target >= bytes.Length) { Skip(sseq, track, opcode); break; }
                if (followSharedArea && target >= limit) limit = bytes.Length;
                track.Events++; sseq.CommandsDecoded++;
                if (opcode == 0x95)
                {
                    sseq.Calls++;
                    if (callStack.Count >= MaxCallDepth) { Skip(sseq, track, opcode); at += 4; continue; }
                    callStack.Add(at + 4);
                    sseq.CallsFollowed++;
                    at = target; continue;
                }
                sseq.Jumps++;
                int passes;
                jumpPasses.TryGetValue(target, out passes);
                if (passes >= MaxLoopPasses) { sseq.LoopBoundReached = true; at += 4; continue; }
                jumpPasses[target] = passes + 1;
                sseq.JumpsFollowed++;
                at = target; continue;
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
            else if (opcode >= 0xC0 && opcode <= 0xDF)
            {
                // Width 2 is proved for these opcodes; keep the operand byte for the MIDI writer.
                sseq.ControlList.Add(new DqixSseqControl { Track = track.Index, Tick = ticks, Opcode = opcode, Value = bytes[at + 1] });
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
        if (Calls > 0 || Jumps > 0)
            text.Append("; control flow followed: ").Append(CallsFollowed).Append(" of ").Append(Calls).Append(" call(s), ")
                .Append(Returns).Append(" return(s), ").Append(JumpsFollowed).Append(" of ").Append(Jumps).Append(" jump(s)")
                .Append(LoopBoundReached ? ", loop bound reached (one pass per target)" : "");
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
// Standard MIDI file, format 1, written from a parsed SSEQ. Track 0 holds the tempo and time
// signature events; every SSEQ track becomes its own MIDI track with channel = track index, and
// track 10 keeps the drum channel. One MIDI tick is two SSEQ ticks at 96 ticks per quarter, so a
// quarter note (48 SSEQ ticks) is exactly 96 ticks and nothing is rounded. Control events follow
// the loveemu sseq2mid mapping (C0 pan CC10, C1 volume CC7, C2 master volume SysEx, C3 transpose
// RPN, C4 pitch bend, C5 bend range RPN, C7 mono/poly, C9 portamento control, CA modulation CC1,
// CB rate CC76, CD depth CC77, CE portamento, CF portamento time, D5 expression CC11). Opcodes
// with no MIDI mapping in the reference are counted, never guessed. The reader follows calls and
// one pass of each jump; loops are not repeated in the file.
public static class DqixMidiExport
{
    public const int Division = 96;
    static void Need(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }

    public sealed class Result
    {
        public string Path, Summary;
        public int Tracks, Notes, TempoEvents, LeftTicks, RightTicks, DrumTracks;
        // A note whose stored velocity is 0 still sounds in the sequence (the velocity flag makes the
        // player supply the level), but MIDI reads a note-on of velocity 0 as a note-off. Those events
        // are written at velocity 1 and counted here, so the loss is stated instead of hidden.
        public int ZeroVelocityNotes;
        // Source control events written through the reference mapping, source control events with no
        // MIDI mapping, the MIDI control messages actually emitted (some source events expand to
        // three RPN messages), and the master-volume SysEx count (a subset of ControlEvents).
        public int ControlEvents, UnmappedControlEvents, ControlMessages, MasterVolumeEvents;
        public long Bytes;
    }

    public static string Summary(Result result)
    {
        if (result == null) return "no MIDI export";
        return "MIDI: " + result.Tracks + " track(s), " + result.Notes + " note(s), " + result.TempoEvents + " tempo event(s), "
            + result.ControlEvents + " control event(s) mapped, " + result.UnmappedControlEvents + " control event(s) unmapped, ticks "
            + result.LeftTicks + ".." + result.RightTicks + ", " + result.Bytes + " byte(s) at " + Division + " ticks per quarter"
            + (result.ZeroVelocityNotes > 0 ? "; " + result.ZeroVelocityNotes + " note(s) carried velocity 0 and were written at velocity 1" : "")
            + ".";
    }

    // The whole file is bytes. A string in this path would turn every status byte above 0x7F into '?',
    // which is what broke the first attempt: no string and no text encoding is used here.
    public static Result Export(DqixSseq sequence, string destinationFile)
    {
        Need(sequence != null, "A parsed sequence is required.");
        Need(!String.IsNullOrEmpty(destinationFile), "A destination file is required.");
        string full = DqixExportRules.RequireNewFile(destinationFile, "WAV file name");
        string directory = Path.GetDirectoryName(full);
        if (!String.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

        List<byte[]> tracks = new List<byte[]>();
        tracks.Add(ConductorTrack(sequence));
        Result result = new Result();
        int lastTick = 0;
        foreach (DqixSseqTrack track in sequence.TrackList)
        {
            bool hasControl = false;
            foreach (DqixSseqControl control in sequence.ControlList) if (control.Track == track.Index) { hasControl = true; break; }
            if (track.NoteList.Count == 0 && !hasControl) continue;
            tracks.Add(PartTrack(sequence, track, result));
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

    sealed class MidiEvent
    {
        public int Tick, Order, Seq;
        public byte[] Data;
    }

    static void AddEvent(List<MidiEvent> events, ref int seq, int tick, int order, byte[] data)
    {
        events.Add(new MidiEvent { Tick = tick, Order = order, Seq = seq++, Data = data });
    }

    static byte[] Control(int channel, int controller, int value)
    {
        return new byte[] { (byte)(0xB0 | channel), (byte)(controller & 0x7F), (byte)(Math.Max(0, Math.Min(127, value)) & 0x7F) };
    }

    // One control event, mapped as the reference converter records it. An opcode the reference has
    // no MIDI mapping for is counted as unmapped and writes nothing.
    static void AddControlEvents(List<MidiEvent> events, ref int seq, DqixSseqControl control, int channel, Result result)
    {
        int tick = checked((int)control.Tick * 2);
        int v = control.Value & 0xFF;
        int before = result.ControlEvents;
        switch (control.Opcode)
        {
            case 0xC0: // Pan
                AddEvent(events, ref seq, tick, 1, Control(channel, 10, v & 0x7F)); result.ControlEvents++; break;
            case 0xC1: // Volume
                AddEvent(events, ref seq, tick, 1, Control(channel, 7, v & 0x7F)); result.ControlEvents++; break;
            case 0xC2: // Master Volume: universal SysEx F0 7F 7F 04 01 00 vv F7, with SMF length 7
                AddEvent(events, ref seq, tick, 1, new byte[] { 0xF0, 0x07, 0x7F, 0x7F, 0x04, 0x01, 0x00, (byte)(v & 0x7F), 0xF7 });
                result.ControlEvents++; result.MasterVolumeEvents++; break;
            case 0xC3: // Transpose: RPN 2 (coarse tuning)
            {
                int transpose = unchecked((sbyte)v);
                AddEvent(events, ref seq, tick, 1, Control(channel, 101, 0));
                AddEvent(events, ref seq, tick, 1, Control(channel, 100, 2));
                AddEvent(events, ref seq, tick, 1, Control(channel, 6, 64 + transpose));
                result.ControlEvents++; break;
            }
            case 0xC4: // Pitch bend: signed byte * 64, 14-bit centered at 8192
            {
                int bend = unchecked((sbyte)v) * 64;
                int value = Math.Max(0, Math.Min(16383, 8192 + bend));
                AddEvent(events, ref seq, tick, 1, new byte[] { (byte)(0xE0 | channel), (byte)(value & 0x7F), (byte)((value >> 7) & 0x7F) });
                result.ControlEvents++; break;
            }
            case 0xC5: // Pitch bend range: RPN 0
                AddEvent(events, ref seq, tick, 1, Control(channel, 101, 0));
                AddEvent(events, ref seq, tick, 1, Control(channel, 100, 0));
                AddEvent(events, ref seq, tick, 1, Control(channel, 6, v & 0x7F));
                result.ControlEvents++; break;
            case 0xC6: // Priority: no MIDI mapping in the reference converter
                result.UnmappedControlEvents++; break;
            case 0xC7: // Mono/Poly
                AddEvent(events, ref seq, tick, 1, Control(channel, v != 0 ? 126 : 127, 0)); result.ControlEvents++; break;
            case 0xC8: // Tie: not implemented in the reference converter
                result.UnmappedControlEvents++; break;
            case 0xC9: // Portamento control
                AddEvent(events, ref seq, tick, 1, Control(channel, 84, v & 0x7F)); result.ControlEvents++; break;
            case 0xCA: // Modulation depth
                AddEvent(events, ref seq, tick, 1, Control(channel, 1, v & 0x7F)); result.ControlEvents++; break;
            case 0xCB: // Modulation speed
                AddEvent(events, ref seq, tick, 1, Control(channel, 76, 64 + (v / 2))); result.ControlEvents++; break;
            case 0xCC: // Modulation type: no MIDI mapping in the reference converter
                result.UnmappedControlEvents++; break;
            case 0xCD: // Modulation range
                AddEvent(events, ref seq, tick, 1, Control(channel, 77, 64 + (v / 2))); result.ControlEvents++; break;
            case 0xCE: // Portamento on/off
                AddEvent(events, ref seq, tick, 1, Control(channel, 65, v != 0 ? 127 : 0)); result.ControlEvents++; break;
            case 0xCF: // Portamento time
                AddEvent(events, ref seq, tick, 1, Control(channel, 5, v & 0x7F)); result.ControlEvents++; break;
            case 0xD0: // Attack rate: the reference deliberately does not emit a MIDI event
            case 0xD1: // Decay rate
            case 0xD2: // Sustain rate
            case 0xD3: // Release rate
            case 0xD4: // Loop start: loop markers are not part of this one-pass export
            case 0xD6: // Print variable
                result.UnmappedControlEvents++; break;
            case 0xD5: // Expression
                AddEvent(events, ref seq, tick, 1, Control(channel, 11, v & 0x7F)); result.ControlEvents++; break;
            default:
                result.UnmappedControlEvents++; break;
        }
        if (result.ControlEvents > before)
            result.ControlMessages += (control.Opcode == 0xC3 || control.Opcode == 0xC5) ? 3 : 1;
    }

    // One part: program changes, control events and note pairs sorted by tick, then end of track.
    // Channel is the part index, so part 9 keeps the drum channel.
    static byte[] PartTrack(DqixSseq sequence, DqixSseqTrack track, Result result)
    {
        int channel = Math.Min(15, track.Index);
        List<MidiEvent> events = new List<MidiEvent>();
        int seq = 0;
        foreach (DqixSseqInstrument instrument in sequence.Instruments)
        {
            if (instrument.Track != track.Index) continue;
            AddEvent(events, ref seq, checked((int)instrument.Tick * 2), 0,
                new byte[] { (byte)(0xC0 | channel), (byte)(instrument.Program & 0x7F) });
        }
        foreach (DqixSseqControl control in sequence.ControlList)
        {
            if (control.Track != track.Index) continue;
            AddControlEvents(events, ref seq, control, channel, result);
        }
        foreach (DqixSseqNote note in track.NoteList)
        {
            int on = checked((int)note.Tick * 2);
            int off = checked((int)((note.Tick + Math.Max(1, note.Duration)) * 2));
            int velocity = note.Velocity & 0x7F;
            if (velocity == 0)
            {
                // Velocity 0 in a note-on event is a note-off in standard MIDI, which would drop a note
                // the sequence plays. The level is lifted to the quietest audible value and counted.
                velocity = 1;
                result.ZeroVelocityNotes++;
            }
            AddEvent(events, ref seq, off, 2, new byte[] { (byte)(0x80 | channel), (byte)(note.Key & 0x7F), 0 });
            AddEvent(events, ref seq, on, 3, new byte[] { (byte)(0x90 | channel), (byte)(note.Key & 0x7F), (byte)velocity });
        }
        events.Sort(delegate(MidiEvent a, MidiEvent b)
        {
            int cmp = a.Tick.CompareTo(b.Tick);
            if (cmp != 0) return cmp;
            cmp = a.Order.CompareTo(b.Order);
            if (cmp != 0) return cmp;
            return a.Seq.CompareTo(b.Seq);
        });
        Blob body = new Blob();
        int last = 0;
        foreach (MidiEvent pair in events)
        {
            int delta = pair.Tick - last;
            if (delta < 0) delta = 0;
            body.Var(delta);
            body.Bytes(pair.Data);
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

// ---------------------------------------------------------------------------------------------
// SDAT index entries, banks, and sequenced playback (R5).
//
// An INFO list is a record table: a 32-bit count, then one 32-bit offset per entry, and the entry
// record at INFO+offset starts with the FAT file id (GBATEK: SDAT INFO lists, SBNK BANK entries).
// Reading the row itself as a file id is right for entry 0 only, which is why a one-sequence file
// looked correct and every later sequence or bank pointed at the wrong FAT record.
public static class DqixSdatIndex
{
    static void Need(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
    static int U16(byte[] b, int p) { Need(p >= 0 && p + 2 <= b.Length, "SDAT index read past the file at " + p + "."); return b[p] | b[p + 1] << 8; }
    static uint U32(byte[] b, int p) { Need(p >= 0 && p + 4 <= b.Length, "SDAT index read past the file at " + p + "."); return (uint)(b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24); }
    static void Blocks(byte[] sdat, out int info, out int fat)
    {
        Need(sdat != null && sdat.Length >= 0x40, "SDAT is too small to hold an index.");
        Need(System.Text.Encoding.ASCII.GetString(sdat, 0, 4) == "SDAT", "Not an SDAT file.");
        info = (int)U32(sdat, 0x18); fat = (int)U32(sdat, 0x20);
        Need(info > 0 && info + 0x28 <= sdat.Length, "SDAT INFO offset is outside the file.");
        Need(fat > 0 && fat + 12 <= sdat.Length, "SDAT FAT offset is outside the file.");
    }
    public static int FatCount(byte[] sdat)
    {
        int info, fat; Blocks(sdat, out info, out fat);
        uint count = U32(sdat, fat + 8);
        Need(count <= 65535 && fat + 12 + count * 16L <= sdat.Length, "SDAT FAT declares " + count + " file(s).");
        return (int)count;
    }
    public static int[] ListFileIds(byte[] sdat, int listIndex)
    {
        int info, fat; Blocks(sdat, out info, out fat);
        Need(listIndex >= 0 && listIndex < 8, "INFO list " + listIndex + " is outside the eight declared lists.");
        uint listOffset = U32(sdat, info + 8 + listIndex * 4);
        if (listOffset == 0) return new int[0];
        Need(listOffset >= 8 && info + listOffset + 4 <= sdat.Length, "INFO list " + listIndex + " offset leaves the file.");
        uint count = U32(sdat, info + (int)listOffset);
        Need(count <= 65535 && info + listOffset + 4 + count * 4L <= sdat.Length, "INFO list " + listIndex + " declares " + count + " entries.");
        int[] ids = new int[count];
        int fatCount = FatCount(sdat);
        for (int i = 0; i < count; i++)
        {
            uint entry = U32(sdat, info + (int)listOffset + 4 + i * 4);
            // Retail files keep a leading zero row for "no entry here" (DQIX bgm.sdat has one in each
            // list), so a zero offset is unused, not an error.
            if (entry == 0) { ids[i] = -1; continue; }
            Need(info + entry + 2 <= sdat.Length, "INFO list " + listIndex + " entry " + i + " leaves the file.");
            int id = U16(sdat, info + (int)entry);
            Need(id == 0xFFFF || id < fatCount, "INFO list " + listIndex + " entry " + i + " names FAT file " + id + " of " + fatCount + ".");
            ids[i] = id == 0xFFFF ? -1 : id;
        }
        return ids;
    }
    public static byte[] FileBytes(byte[] sdat, int fileId)
    {
        int offset, size; Record(sdat, fileId, out offset, out size);
        byte[] bytes = new byte[size];
        Array.Copy(sdat, offset, bytes, 0, size);
        return bytes;
    }
    // The absolute offset of one list entry record, which starts with the FAT file id at +0 and, for
    // banks, the four associated wave-archive slots at +4.
    public static int EntryRecordOffset(byte[] sdat, int listIndex, int entryIndex)
    {
        int info, fat; Blocks(sdat, out info, out fat);
        Need(listIndex >= 0 && listIndex < 8, "INFO list " + listIndex + " is outside the eight declared lists.");
        uint listOffset = U32(sdat, info + 8 + listIndex * 4);
        Need(listOffset >= 8 && info + listOffset + 4 <= sdat.Length, "INFO list " + listIndex + " offset leaves the file.");
        uint count = U32(sdat, info + (int)listOffset);
        Need(entryIndex >= 0 && entryIndex < count, "INFO list " + listIndex + " entry " + entryIndex + " is outside 0.." + ((long)count - 1) + ".");
        uint entry = U32(sdat, info + (int)listOffset + 4 + entryIndex * 4);
        Need(entry > 0 && info + entry + 12 <= sdat.Length, "INFO list " + listIndex + " entry " + entryIndex + " leaves the file.");
        return info + (int)entry;
    }
    // The sequence's bank comes from its own entry record, not from its place in the list. The record
    // holds the bank list entry at +4 (u16), then volume and priority at +6 and the player entry at
    // +12. Measured on this ROM's bgm.sdat: all 64 used sequences name a used bank, 60 of them the
    // same index, and sequences 59, 60, 62 and 64 share a neighbour's bank (57 or 58). Matching by
    // index would name an unused bank for 59 and 64, which is the defect this replaces.
    public static int SequenceBank(byte[] sdat, int sequenceIndex)
    {
        int record = EntryRecordOffset(sdat, 0, sequenceIndex);
        Need(record + 6 <= sdat.Length, "SDAT sequence record " + sequenceIndex + " leaves the file.");
        int entry = U16(sdat, record + 4);
        int[] banks = ListFileIds(sdat, 2);
        if (entry >= banks.Length || banks[entry] < 0) return -1;
        return entry;
    }
    public static void Record(byte[] sdat, int fileId, out int offset, out int size)
    {
        int info, fat; Blocks(sdat, out info, out fat);
        int count = FatCount(sdat);
        Need(fileId >= 0 && fileId < count, "FAT file " + fileId + " is outside 0.." + (count - 1) + ".");
        offset = (int)U32(sdat, fat + 12 + fileId * 16);
        size = (int)U32(sdat, fat + 16 + fileId * 16);
        Need(offset >= 0 && size >= 0 && offset + (long)size <= sdat.Length, "FAT file " + fileId + " leaves the file.");
    }
}

public sealed class DqixSdatBank
{
    public int Index, FileId, Bytes;
    public readonly int[] WaveArchives = new int[] { -1, -1, -1, -1 };
    public string Describe()
    {
        System.Text.StringBuilder text = new System.Text.StringBuilder();
        text.Append("SBNK bank ").Append(Index).Append(" (FAT ").Append(FileId).Append(", ").Append(Bytes).Append(" bytes); wave archive slot(s): ");
        bool any = false;
        for (int i = 0; i < WaveArchives.Length; i++)
        {
            if (WaveArchives[i] < 0) continue;
            if (any) text.Append(", ");
            text.Append(i).Append("=").Append(WaveArchives[i]);
            any = true;
        }
        return text.Append(any ? "." : "none.").ToString();
    }
}

// One note definition: the sample to play, the SWAR slot that holds it, the key the sample was
// recorded at, and the envelope the bank asks for.
public sealed class DqixSbnkNote
{
    public int LowKey, HighKey, SampleNumber, WaveSlot, Note, Attack, Decay, Sustain, Release, Pan;
}

public sealed class DqixSbnkInstrument
{
    public int Program, RecordType;
    public readonly List<DqixSbnkNote> Notes = new List<DqixSbnkNote>();
    public DqixSbnkNote For(int key)
    {
        foreach (DqixSbnkNote note in Notes) if (key >= note.LowKey && key <= note.HighKey) return note;
        return null;
    }
}

// What a bank holds that this reader cannot play. A program with an unknown record type is counted
// here instead of aborting the whole bank: the rest of the bank is still real, and the caller reports
// the number so an unsupported instrument is never silently replaced by another one.
public sealed class DqixSbnkReport
{
    public int UnsupportedPrograms;
    public readonly List<int> UnsupportedProgramNumbers = new List<int>();
}

public static class DqixSbnk
{
    public const int MaxBytes = 4194304;
    static void Need(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
    static int U16(byte[] b, int p) { Need(p >= 0 && p + 2 <= b.Length, "SBNK read past the file at " + p + "."); return b[p] | b[p + 1] << 8; }
    static uint U32(byte[] b, int p) { Need(p >= 0 && p + 4 <= b.Length, "SBNK read past the file at " + p + "."); return (uint)(b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24); }
    public static DqixSdatBank ReadBank(byte[] sdat, int bankIndex)
    {
        int[] ids = DqixSdatIndex.ListFileIds(sdat, 2);
        Need(ids.Length > 0, "The SDAT declares no bank list.");
        Need(bankIndex >= 0 && bankIndex < ids.Length, "Bank " + bankIndex + " is outside 0.." + (ids.Length - 1) + ".");
        Need(ids[bankIndex] >= 0, "Bank " + bankIndex + " is unused.");
        DqixSdatBank bank = new DqixSdatBank();
        bank.Index = bankIndex; bank.FileId = ids[bankIndex];
        int offset, size; DqixSdatIndex.Record(sdat, bank.FileId, out offset, out size);
        bank.Bytes = size;
        int record = DqixSdatIndex.EntryRecordOffset(sdat, 2, bankIndex);
        for (int slot = 0; slot < 4; slot++)
        {
            int archive = U16(sdat, record + 4 + slot * 2);
            bank.WaveArchives[slot] = archive == 0xFFFF ? -1 : archive;
        }
        return bank;
    }
    public static List<DqixSbnkInstrument> Read(byte[] sdat, int bankIndex)
    {
        return Read(sdat, bankIndex, null);
    }
    public static List<DqixSbnkInstrument> Read(byte[] sdat, int bankIndex, DqixSbnkReport report)
    {
        DqixSdatBank bank = ReadBank(sdat, bankIndex);
        Need(bank.Bytes >= 0x40 && bank.Bytes <= MaxBytes, "SBNK " + bank.FileId + " is " + bank.Bytes + " bytes.");
        byte[] bytes = DqixSdatIndex.FileBytes(sdat, bank.FileId);
        Need(System.Text.Encoding.ASCII.GetString(bytes, 0, 4) == "SBNK", "FAT file " + bank.FileId + " is not an SBNK.");
        Need(System.Text.Encoding.ASCII.GetString(bytes, 0x10, 4) == "DATA", "SBNK " + bank.FileId + " has no DATA block.");
        int count = (int)U32(bytes, 0x38);
        Need(count >= 0 && count <= 1024 && 0x3C + count * 4L + 10 <= bytes.Length, "SBNK " + bank.FileId + " declares " + count + " instrument(s).");
        int table = 0x3C;
        List<DqixSbnkInstrument> instruments = new List<DqixSbnkInstrument>();
        for (int program = 0; program < count; program++)
        {
            int recordType = bytes[table + program * 4];
            int offset = U16(bytes, table + program * 4 + 1);
            // An unused program is written as type 0 with a zero offset. Type 0 itself is a plain note
            // definition, so the offset alone says whether the slot is used: retail se_norm and se_btl
            // banks name their plain-note programs as 0 with a real offset, and skipping type 0 here
            // lost 757 and 1,245 notes.
            if (offset == 0) continue;
            DqixSbnkInstrument instrument = new DqixSbnkInstrument();
            instrument.Program = program; instrument.RecordType = recordType;
            if (recordType < 16)
            {
                Need(offset + 10 <= bytes.Length, "SBNK " + bank.FileId + " program " + program + " leaves the file.");
                instrument.Notes.Add(Note(bytes, offset, 0, 127));
            }
            else if (recordType == 16)
            {
                int low = bytes[offset], high = bytes[offset + 1];
                Need(high >= low && high <= 127, "SBNK " + bank.FileId + " program " + program + " names key range " + low + ".." + high + ".");
                // The range entry holds one 12-byte record per key: two bytes, then the definition.
                for (int key = low; key <= high; key++)
                {
                    int at = offset + 2 + (key - low) * 12 + 2;
                    Need(at + 10 <= bytes.Length, "SBNK " + bank.FileId + " program " + program + " key " + key + " leaves the file.");
                    instrument.Notes.Add(Note(bytes, at, key, key));
                }
            }
            else if (recordType == 17)
            {
                int[] ends = new int[8];
                for (int i = 0; i < 8; i++) ends[i] = bytes[offset + i];
                int low = 0;
                for (int i = 0; i < 8; i++)
                {
                    int high = ends[i];
                    if (high == 0) break;
                    if (high < low) { low = high + 1; continue; }
                    int at = offset + 8 + i * 12 + 2;
                    Need(at + 10 <= bytes.Length, "SBNK " + bank.FileId + " program " + program + " region " + i + " leaves the file.");
                    instrument.Notes.Add(Note(bytes, at, low, high));
                    low = high + 1;
                    if (low > 127) break;
                }
            }
            else
            {
                if (report == null) throw new InvalidDataException("SBNK " + bank.FileId + " program " + program + " uses record type " + recordType + ", which is not a note, range or regional definition.");
                report.UnsupportedPrograms++;
                report.UnsupportedProgramNumbers.Add(program);
                continue;
            }
            instruments.Add(instrument);
        }
        return instruments;
    }
    static DqixSbnkNote Note(byte[] bytes, int at, int low, int high)
    {
        DqixSbnkNote note = new DqixSbnkNote();
        note.LowKey = low; note.HighKey = high;
        note.SampleNumber = U16(bytes, at); note.WaveSlot = U16(bytes, at + 2);
        note.Note = bytes[at + 4]; note.Attack = bytes[at + 5]; note.Decay = bytes[at + 6];
        note.Sustain = bytes[at + 7]; note.Release = bytes[at + 8]; note.Pan = bytes[at + 9];
        return note;
    }
}

public sealed class DqixSequenceRenderResult
{
    public byte[] Wav;
    // Preview is true for a bounded playback render and false for a full-length export. The two are
    // separate on purpose: a preview may stop early, an export may not, and the caller can never
    // mistake one for the other.
    public bool Preview;
    public int SampleRate, Milliseconds, Notes, Voices, UnresolvedNotes, SkippedNotes, ClippedSamples;
    // Bank instruments the renderer could not resolve (unknown record type, or a program change the
    // bank does not define) and loop bounds reached while following control flow.
    public int UnsupportedInstruments, LoopBounds;
    // Why a note did not become a voice. Every unresolved note lands in exactly one field, so the
    // fields add up to UnresolvedNotes and a reader gap is never mixed up with missing game data.
    public int UnresolvedNoProgram, UnresolvedUnsupportedType, UnresolvedNoKeyRange, UnresolvedEmptyWaveSlot;
    public int UnresolvedMissingSample, UnresolvedUndecodable;
    public string CauseSummary()
    {
        if (UnresolvedNotes <= 0) return "none";
        System.Text.StringBuilder text = new System.Text.StringBuilder();
        AppendCause(text, UnresolvedNoProgram, "no program of that number in the bank");
        AppendCause(text, UnresolvedUnsupportedType, "instrument type not read");
        AppendCause(text, UnresolvedNoKeyRange, "no key range holds the key");
        AppendCause(text, UnresolvedEmptyWaveSlot, "wave slot is empty");
        AppendCause(text, UnresolvedMissingSample, "sample number not in the wave archive");
        AppendCause(text, UnresolvedUndecodable, "sample not decodable");
        return text.ToString();
    }
    static void AppendCause(System.Text.StringBuilder text, int count, string label)
    {
        if (count <= 0) return;
        if (text.Length > 0) text.Append(", ");
        text.Append(count).Append(' ').Append(label);
    }
    public int BankIndex, BankFileId;
    public long SequenceTicks;
    // The length the sequence really needs, the ceiling that applied, and the sentence written into
    // the WAV itself, so a truncated render cannot be mistaken for a complete one.
    public int SequenceLengthMs, ExportCeilingMs;
    public string Statement;
    public string Detail;
}

// Offline render of one SSEQ sequence with one SBNK bank: every note picks the instrument in force
// on its track at that tick, the instrument resolves the key to a note definition, and the note
// definition names an SWAR slot and a sample inside it. The mix is mono at the Nitro output rate.
// The SSEQ reader now follows calls and one loop pass, so the notes heard here are the notes the
// sequence plays; a sample's own bank loop is still honoured.
//
// Two lengths exist and never share a number by accident: a preview is bounded (15 s) and reports
// Preview=true, a full export runs to the end of the parsed sequence and reports Preview=false.
public static class DqixSequenceAudio
{
    public const int SampleRate = 32768;
    // A preview is bounded so playback starts at once; it says so in the WAV it produces.
    public const int MaxMilliseconds = 15000;
    // An export is never cut. A sequence that needs more than this is refused, with its own length and
    // this ceiling in the message, instead of being written short: 30 minutes at 32,768 Hz mono 16-bit
    // is 118 MB of PCM, which is the largest render this app will hold in memory in one piece.
    public const int MaxExportMilliseconds = 1800000;
    static void Need(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }

    public static DqixSequenceRenderResult RenderWav(byte[] sdat, DqixSdatArchive archive, DqixSseq sseq, int bankIndex, int maxMilliseconds)
    {
        return RenderWav(sdat, archive, sseq, bankIndex, maxMilliseconds, CancellationToken.None);
    }

    public static DqixSequenceRenderResult RenderWav(byte[] sdat, DqixSdatArchive archive, DqixSseq sseq, int bankIndex, int maxMilliseconds, CancellationToken cancel)
    {
        return Render(sdat, archive, sseq, bankIndex, maxMilliseconds, true, cancel);
    }

    // The full-length export. It runs to the sequence's own end, and a sequence past the ceiling is
    // refused rather than shortened.
    public static DqixSequenceRenderResult RenderFullWav(byte[] sdat, DqixSdatArchive archive, DqixSseq sseq, int bankIndex)
    {
        return RenderFullWav(sdat, archive, sseq, bankIndex, CancellationToken.None);
    }

    public static DqixSequenceRenderResult RenderFullWav(byte[] sdat, DqixSdatArchive archive, DqixSseq sseq, int bankIndex, CancellationToken cancel)
    {
        return Render(sdat, archive, sseq, bankIndex, MaxExportMilliseconds, false, cancel);
    }

    static DqixSequenceRenderResult Render(byte[] sdat, DqixSdatArchive archive, DqixSseq sseq, int bankIndex, int maxMilliseconds, bool preview, CancellationToken cancel)
    {
        Need(sdat != null && archive != null && sseq != null, "A sequence, its SDAT and the parsed archive are required.");
        int limit = preview ? MaxMilliseconds : MaxExportMilliseconds;
        Need(maxMilliseconds > 0 && maxMilliseconds <= limit, (preview ? "Preview" : "Export") + " length " + maxMilliseconds + " ms is outside 1.." + limit + ".");
        cancel.ThrowIfCancellationRequested();
        DqixSdatBank bank = DqixSbnk.ReadBank(sdat, bankIndex);
        DqixSbnkReport bankReport = new DqixSbnkReport();
        List<DqixSbnkInstrument> instruments = DqixSbnk.Read(sdat, bankIndex, bankReport);
        Need(instruments.Count > 0, "Bank " + bankIndex + " holds no playable instrument.");

        // Tempo map: the value in force at a tick, starting from the default 120 BPM at tick 0.
        List<DqixSseqTempo> tempo = new List<DqixSseqTempo>();
        tempo.Add(new DqixSseqTempo { Tick = 0, Value = 120 });
        foreach (DqixSseqTempo change in sseq.TempoList)
        {
            int insert = tempo.Count;
            for (int i = 0; i < tempo.Count; i++) if (tempo[i].Tick > change.Tick) { insert = i; break; }
            tempo.Insert(insert, change);
        }
        double[] tempoAtTick = new double[tempo.Count];
        double[] tempoAtMs = new double[tempo.Count];
        double[] tempoAtValue = new double[tempo.Count];
        double elapsed = 0;
        for (int i = 0; i < tempo.Count; i++)
        {
            tempoAtTick[i] = tempo[i].Tick; tempoAtMs[i] = elapsed; tempoAtValue[i] = tempo[i].Value;
            if (i + 1 < tempo.Count) elapsed += (tempo[i + 1].Tick - tempo[i].Tick) * 60000.0 / (48.0 * tempo[i].Value);
        }
        double endMs = TickToMilliseconds(tempoAtTick, tempoAtMs, tempoAtValue, sseq.TickRange) + 400;
        int sequenceLengthMs = (int)Math.Min(Int32.MaxValue, Math.Round(endMs));
        if (preview)
        {
            // A preview is bounded on purpose and its WAV says so; this is not a truncation claim.
            if (endMs > maxMilliseconds) endMs = maxMilliseconds;
        }
        else if (endMs > maxMilliseconds)
        {
            // An export is never cut short. The refusal carries both numbers so the caller can decide.
            throw new InvalidDataException("Export refused: this sequence runs " + sequenceLengthMs + " ms and the export ceiling is "
                + maxMilliseconds + " ms. No file was written: an export is never truncated.");
        }
        int frames = (int)(endMs * SampleRate / 1000.0);
        Need(frames > 0, "The sequence is empty at this bank.");
        float[] mix = new float[frames];

        Dictionary<int, short[]> decoded = new Dictionary<int, short[]>();
        DqixSequenceRenderResult result = new DqixSequenceRenderResult();
        result.SampleRate = SampleRate; result.Preview = preview;
        result.BankIndex = bankIndex; result.BankFileId = bank.FileId;
        result.SequenceTicks = sseq.TickRange;
        result.SequenceLengthMs = sequenceLengthMs;
        result.ExportCeilingMs = maxMilliseconds;
        result.UnsupportedInstruments = bankReport.UnsupportedPrograms;
        result.LoopBounds = sseq.LoopBoundReached ? 1 : 0;
        HashSet<int> missingPrograms = new HashSet<int>();
        foreach (DqixSseqTrack track in sseq.TrackList)
        {
            List<DqixSseqInstrument> changes = new List<DqixSseqInstrument>();
            foreach (DqixSseqInstrument change in sseq.Instruments) if (change.Track == track.Index) changes.Add(change);
            int changeAt = 0;
            int program = 0;
            DqixSbnkInstrument instrument = Find(instruments, 0);
            // A program the bank lists with a type this reader does not read is a different cause from a
            // program the bank does not hold at all, so the two are counted apart.
            bool typeNotRead = instrument == null && UnsupportedProgram(bankReport, 0);
            foreach (DqixSseqNote note in track.NoteList)
            {
                // A long render runs on a worker with a cancel token; every 64th note is enough to stop
                // within a few milliseconds without paying for a check per voice.
                if ((result.Notes & 0x3F) == 0) cancel.ThrowIfCancellationRequested();
                while (changeAt < changes.Count && changes[changeAt].Tick <= note.Tick)
                {
                    // A program the bank does not define is counted and leaves the track without an
                    // instrument until a defined one is selected. It is never played with program 0
                    // or with whatever instrument happened to be current.
                    DqixSbnkInstrument switchedIn = Find(instruments, changes[changeAt].Program);
                    program = changes[changeAt].Program;
                    if (switchedIn == null)
                    {
                        instrument = null;
                        typeNotRead = UnsupportedProgram(bankReport, program);
                        if (missingPrograms.Add(program)) result.UnsupportedInstruments++;
                    }
                    else { instrument = switchedIn; typeNotRead = false; }
                    changeAt++;
                }
                result.Notes++;
                if (instrument == null)
                {
                    result.UnresolvedNotes++;
                    if (typeNotRead) result.UnresolvedUnsupportedType++; else result.UnresolvedNoProgram++;
                    continue;
                }
                DqixSbnkNote definition = instrument.For(note.Key);
                if (definition == null) { result.UnresolvedNotes++; result.UnresolvedNoKeyRange++; continue; }
                if (definition.WaveSlot < 0 || definition.WaveSlot >= bank.WaveArchives.Length || bank.WaveArchives[definition.WaveSlot] < 0) { result.UnresolvedNotes++; result.UnresolvedEmptyWaveSlot++; continue; }
                int sampleIndex = SampleIndex(archive, bank.WaveArchives[definition.WaveSlot], definition.SampleNumber);
                if (sampleIndex < 0) { result.UnresolvedNotes++; result.UnresolvedMissingSample++; continue; }
                short[] source;
                if (!decoded.TryGetValue(sampleIndex, out source))
                {
                    try { source = DqixAudioDecode.DecodeSample(sdat, archive.Samples[sampleIndex]); }
                    catch (InvalidDataException) { source = null; }
                    decoded[sampleIndex] = source;
                }
                if (source == null || source.Length == 0) { result.UnresolvedNotes++; result.UnresolvedUndecodable++; continue; }
                DqixSdatSample sample = archive.Samples[sampleIndex];

                double startMs = TickToMilliseconds(tempoAtTick, tempoAtMs, tempoAtValue, note.Tick);
                double stopMs = TickToMilliseconds(tempoAtTick, tempoAtMs, tempoAtValue, note.Tick + note.Duration);
                int start = (int)(startMs * SampleRate / 1000.0);
                int length = (int)((stopMs - startMs) * SampleRate / 1000.0);
                if (start >= frames) { result.SkippedNotes++; continue; }
                if (length < 1) length = 1;
                if (start + length > frames) length = frames - start;
                if (start < 0) { length += start; start = 0; }
                if (length < 1) { result.SkippedNotes++; continue; }
                result.Voices++;

                double step = Math.Pow(2.0, (note.Key - definition.Note) / 12.0) * (sample.Rate / (double)SampleRate);
                double attack = 0.002 + (127 - definition.Attack) / 127.0 * 0.04;
                double release = 0.01 + (127 - definition.Release) / 127.0 * 0.10;
                // One voice peaks well under full scale, so a chord of several voices does not clip.
                double level = Math.Pow(note.Velocity / 127.0, 1.5) * 0.35;
                double seconds = length / (double)SampleRate;
                // LoopOffset is in 4-byte words, so one word holds 4 PCM8 samples, 2 PCM16 samples or
                // 8 IMA-ADPCM samples.
                int loopStart = 0, loopEnd = source.Length;
                if (sample.Loops)
                {
                    loopStart = sample.LoopOffset * (sample.Codec == 1 ? 2 : sample.Codec == 2 ? 8 : 4);
                    if (loopStart < 0 || loopStart >= loopEnd) loopStart = 0;
                }
                double position = 0;
                for (int i = 0; i < length; i++)
                {
                    if ((i & 0x1FFF) == 0) cancel.ThrowIfCancellationRequested();
                    int at = (int)position;
                    if (at >= loopEnd)
                    {
                        if (!sample.Loops || loopEnd <= loopStart) break;
                        position = loopStart + (position - loopEnd) % (loopEnd - loopStart);
                        at = (int)position;
                    }
                    double envelope = 1;
                    double t = i / (double)SampleRate;
                    if (t < attack) envelope = t / attack;
                    else if (t > seconds - release) envelope = Math.Max(0, (seconds - t) / release);
                    if (envelope <= 0) { position += step; continue; }
                    float value = (float)(source[at] / 32768.0 * level * envelope);
                    mix[start + i] += value;
                    position += step;
                }
            }
        }

        // Normalise the whole preview instead of clipping it: a chord of many voices would otherwise
        // sit on the rail for its whole length.
        double peak = 0;
        for (int i = 0; i < frames; i++) { double magnitude = Math.Abs((double)mix[i]); if (magnitude > peak) peak = magnitude; }
        double scale = peak > 0.9 ? 0.9 / peak : 1.0;
        short[] samples = new short[frames];
        for (int i = 0; i < frames; i++)
        {
            double value = mix[i] * scale;
            if (value > 1) { value = 1; result.ClippedSamples++; }
            if (value < -1) { value = -1; result.ClippedSamples++; }
            samples[i] = (short)Math.Round(value * 32000);
        }
        // A full export can run for minutes, so the length is computed in 64 bits: frames * 1000
        // overflows a 32-bit integer past about 35 minutes and would print a negative length.
        result.Milliseconds = (int)(frames * 1000L / SampleRate);
        // The export states its own length and its own limit inside the file it writes.
        result.Statement = preview
            ? "Bounded preview: the first " + result.Milliseconds + " ms of a " + sequenceLengthMs + " ms sequence. The WAV export runs to the end of the sequence and is never truncated; the export ceiling is " + MaxExportMilliseconds + " ms."
            : "Full sequence: " + result.Milliseconds + " ms at " + SampleRate + " Hz, nothing truncated. Export ceiling " + MaxExportMilliseconds + " ms.";
        result.Wav = DqixAudioDecode.ToWavWithInfo(samples, 1, SampleRate, new string[]
        {
            result.Statement,
            "Bank " + bankIndex + " (FAT " + bank.FileId + ")",
            result.Voices + " of " + result.Notes + " note(s) rendered, " + result.UnresolvedNotes + " unresolved, " + result.SkippedNotes + " skipped past the bound",
        });
        result.Detail = (preview ? "Bounded preview" : "Full export") + ": rendered " + result.Voices + " of " + result.Notes + " note(s) with bank "
            + bankIndex + " (" + bank.Describe() + ")"
            + ", " + result.UnresolvedNotes + " unresolved (" + result.CauseSummary() + ")"
            + ", " + result.UnsupportedInstruments + " unsupported instrument(s)"
            + ", " + result.SkippedNotes + " past the " + maxMilliseconds + " ms " + (preview ? "preview bound" : "ceiling")
            + ", " + (sseq.LoopBoundReached ? "loop bounded to one pass" : "no loop bound reached")
            + ", " + result.Milliseconds + " of " + sequenceLengthMs + " ms at " + SampleRate + " Hz";
        result.Detail += preview ? " (preview)." : " (complete).";
        return result;
    }

    // A program is either in the bank or it is not. There is no fallback instrument: a missing one is
    // reported by the caller, never guessed.
    //
    // Programs 124 and 126 are real in this ROM. Measured on se_btl.sdat: 383 effects name a program 120
    // or above in their own bytes, and 346 resolve fully because their bank holds a drum set (type 16)
    // at that number; banks 206, 208, 231, 254, 280 and 288 each have 127 slots with 124 and 126 in use.
    // The notes that still fail name 124 while their own bank has two slots, so the bank cannot serve
    // them: that is the game data, not a parse fault, and the counters say so per note.
    static DqixSbnkInstrument Find(List<DqixSbnkInstrument> instruments, int program)
    {
        foreach (DqixSbnkInstrument instrument in instruments) if (instrument.Program == program) return instrument;
        return null;
    }
    // True when the bank holds this program but its record type is one this reader does not turn into a
    // note. The note is still unresolved, but the cause is the reader, not a missing program.
    static bool UnsupportedProgram(DqixSbnkReport report, int program)
    {
        return report != null && report.UnsupportedProgramNumbers.Contains(program);
    }
    static int SampleIndex(DqixSdatArchive archive, int waveArchive, int sampleNumber)
    {
        for (int i = 0; i < archive.Samples.Count; i++)
            if (archive.Samples[i].WaveArchive == waveArchive && archive.Samples[i].Index == sampleNumber) return i;
        return -1;
    }
    static double TickToMilliseconds(double[] ticks, double[] milliseconds, double[] tempos, long tick)
    {
        int chosen = 0;
        for (int i = 0; i < ticks.Length; i++) if (ticks[i] <= tick) chosen = i;
        return milliseconds[chosen] + (tick - ticks[chosen]) * 60000.0 / (48.0 * tempos[chosen]);
    }
}
