using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Security.Cryptography;
using System.Text;

public sealed class DqixSpritePreviewClip
{
    public string Name { get; internal set; }
    // Source record order, not an assumed linear playback order.
    public int[] FrameIndices { get; internal set; }
    public uint[] NextStepIndices { get; internal set; }
    public uint[] DurationTicks { get; internal set; }
    public int[] SequenceStepIndices { get; internal set; }
    public int[] DurationsMilliseconds { get; internal set; }
    public bool SequenceVerified { get; internal set; }
    public bool PlaybackVerified { get; internal set; }
    public bool LoopVerified { get; internal set; }
    public bool Loop { get; internal set; }
    public bool TerminalHold { get; internal set; }
    public bool TransformSupported { get; internal set; }
    public string Evidence { get; internal set; }
    public string UnsupportedReason { get; internal set; }
}

public sealed class DqixSpritePreviewDocument
{
    public DqixGraphics.Sprite Sprite { get; internal set; }
    public List<DqixSpritePreviewClip> Clips { get; internal set; }
    public string SourceSHA256 { get; internal set; }
    public string AnimationStatus { get; internal set; }
    public bool AnimationTailValid { get; internal set; }
    public bool TransformSupported { get { return false; } }
    public string RenderStatus
    {
        get { return "Static source-frame composition only: signed part placement, palette transparency and clipping. Runtime camera, rotation, scale, anchoring and external lifetime are not reproduced."; }
    }

    public Bitmap RenderFrame(int frameIndex)
    {
        return DqixGraphics.RenderFrame(Sprite, frameIndex);
    }
}

public static class DqixSpritePreview
{
    private const string RuntimeEvidence =
        "decomp-matching cfa6f3853d38bec8283798dde99c1dc13ead5c13: " +
        "USA loader 02047D50-02047E68 reads 30-byte header, count, 30-byte names and " +
        "next/duration/frame arrays into 12-byte rows; AdvanceStreamRecord0204724c " +
        "follows row.next only when elapsed global ticks > row.duration; " +
        "RecomputeField0x7c starts at row 0. Overlay_17/0218b688 increments " +
        "data_02114e50 per main-loop iteration with pause/speed-dependent synchronization. " +
        "Sprites.md labels 60ths-of-second timing INFERRED, not verified.";

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }

    private static uint U32(byte[] bytes, int offset)
    {
        Require(offset >= 0 && offset <= bytes.Length - 4, "Truncated animation integer.");
        return (uint)(bytes[offset] | bytes[offset + 1] << 8 |
            bytes[offset + 2] << 16 | bytes[offset + 3] << 24);
    }

    public static DqixSpritePreviewDocument Load(byte[] sourceBytes,
        string expectedSourceSHA256, bool wideV4LayoutApproved)
    {
        if (sourceBytes == null) throw new ArgumentNullException("sourceBytes");
        if (expectedSourceSHA256 == null || expectedSourceSHA256.Length != 64)
            throw new ArgumentException("Expected source SHA256 must contain 64 hexadecimal characters.", "expectedSourceSHA256");
        foreach (char c in expectedSourceSHA256)
            if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F')))
                throw new ArgumentException("Expected source SHA256 must contain 64 hexadecimal characters.", "expectedSourceSHA256");
        // Keep the checked bytes private while decoding, even if the caller reuses its buffer.
        byte[] bytes = (byte[])sourceBytes.Clone();
        string hash;
        using (SHA256 sha = SHA256.Create())
            hash = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        Require(String.Equals(hash, expectedSourceSHA256, StringComparison.OrdinalIgnoreCase),
            "Sprite source SHA256 mismatch.");
        DqixGraphics.Sprite sprite = DqixGraphics.ReadSprite(bytes);
        foreach (DqixGraphics.Frame frame in sprite.Frames)
            foreach (DqixGraphics.Part part in frame.Parts)
                Require(sprite.Version != 4 || (part.Width <= 128 && part.Height <= 128) || wideV4LayoutApproved,
                    "Wide version-4 sprite selectors >=5 require exact-source caller layout approval.");
        DqixSpritePreviewDocument document = new DqixSpritePreviewDocument {
            Sprite = sprite, SourceSHA256 = hash, Clips = new List<DqixSpritePreviewClip>(),
            AnimationTailValid = true, AnimationStatus = "No animation tail; static frame stepping only."
        };
        if (sprite.TrailingBytes == 0) return document;
        try
        {
            document.Clips = ReadAnimations(bytes, bytes.Length - sprite.TrailingBytes, sprite.Frames.Count);
            document.AnimationStatus = document.Clips.Count == 0 ?
                "No named animation clips; static frame stepping only." :
                "Named source clips parsed; timed playback unsupported: milliseconds and runtime transforms are not verified. Static frame stepping available.";
        }
        catch (InvalidDataException error)
        {
            // Malformed optional animation data must never enable playback or hide the source frames.
            document.AnimationTailValid = false;
            document.Clips.Clear();
            document.AnimationStatus = "Malformed animation tail; static frame stepping only: " + error.Message;
        }
        return document;
    }

    private static List<DqixSpritePreviewClip> ReadAnimations(byte[] bytes, int offset, int frameCount)
    {
        Require(offset <= bytes.Length - 34, "Truncated sprite animation header.");
        uint rawCount = U32(bytes, offset + 30);
        Require(rawCount <= 4096, "Invalid animation name count.");
        int count = (int)rawCount, cursor = offset + 34;
        Require(count <= (bytes.Length - cursor) / 30, "Truncated animation names.");
        string[] names = new string[count];
        for (int i = 0; i < count; i++)
        {
            int end = cursor;
            while (end < cursor + 30 && bytes[end] != 0) end++;
            Require(end < cursor + 30, "Unterminated animation name.");
            for (int p = cursor; p < end; p++)
                Require(bytes[p] >= 32 && bytes[p] < 127, "Non-ASCII animation name.");
            names[i] = Encoding.ASCII.GetString(bytes, cursor, end - cursor);
            cursor += 30;
        }
        List<DqixSpritePreviewClip> clips = new List<DqixSpritePreviewClip>();
        for (int i = 0; i < count; i++)
        {
            uint rawSteps = U32(bytes, cursor);
            cursor += 4;
            Require(rawSteps <= (uint)((bytes.Length - cursor) / 12), "Truncated animation step arrays.");
            int steps = (int)rawSteps;
            DqixSpritePreviewClip clip = new DqixSpritePreviewClip {
                Name = names[i], FrameIndices = new int[steps], NextStepIndices = new uint[steps],
                DurationTicks = new uint[steps], DurationsMilliseconds = new int[0],
                Evidence = RuntimeEvidence, TransformSupported = false, PlaybackVerified = false
            };
            bool validLinks = true;
            for (int j = 0; j < steps; j++)
            {
                clip.NextStepIndices[j] = U32(bytes, cursor + j * 4);
                clip.DurationTicks[j] = U32(bytes, cursor + steps * 4 + j * 4);
                uint frame = U32(bytes, cursor + steps * 8 + j * 4);
                Require(frame < frameCount, "Animation frame index out of bounds.");
                clip.FrameIndices[j] = (int)frame;
                if (clip.NextStepIndices[j] >= steps) validLinks = false;
            }
            cursor += steps * 12;
            clip.SequenceVerified = validLinks && steps > 0;
            List<int> sequence = new List<int>();
            if (clip.SequenceVerified)
            {
                HashSet<int> visited = new HashSet<int>();
                int step = 0;
                while (visited.Add(step))
                {
                    sequence.Add(step);
                    step = (int)clip.NextStepIndices[step];
                }
                clip.TerminalHold = clip.NextStepIndices[step] == step;
                clip.Loop = step == 0 && !clip.TerminalHold;
                clip.LoopVerified = clip.Loop || clip.TerminalHold;
            }
            clip.SequenceStepIndices = sequence.ToArray();
            clip.UnsupportedReason = !clip.SequenceVerified ?
                "Empty clip or out-of-range next-step index; no verified sequence. " :
                (!clip.LoopVerified ? "Partial cycle: no whole-clip loop/terminal-hold classification. " : "");
            clip.UnsupportedReason += "No verified milliseconds conversion: duration is a global iteration threshold (strict elapsed > duration), not proved 60 Hz. Runtime transforms and external lifetime are unsupported.";
            clips.Add(clip);
        }
        Require(cursor == bytes.Length, "Unexplained sprite animation bytes.");
        return clips;
    }
}
