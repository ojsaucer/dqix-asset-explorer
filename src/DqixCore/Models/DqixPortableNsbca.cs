using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Text;

public sealed class DqixPortableNsbcaTrack
{
    public int Index, Target, Flags;
    public bool HasTranslation, HasRotation, HasScale;
    public bool ConstantTranslation, ConstantRotation, ConstantScale;
    public double[] TranslationX, TranslationY, TranslationZ;
    public int[] RotationIndex;
    public bool[] RotationIsPivot;
    public double[] ScaleX, ScaleY, ScaleZ;
    public string TargetName;
}
public sealed class DqixPortableNsbcaAnimation
{
    public string Source, Name;
    public int Frames, DeclaredTracks, UnknownHeader;
    // Mirrors apicula's CurveInfo check (start_frame < end_frame): one invalid sampled curve
    // makes the converter drop the whole animation, so the clip list must drop it too.
    public bool ConverterRejected;
    public string ConverterRejectReason = "";
    public readonly List<DqixPortableNsbcaTrack> Tracks = new List<DqixPortableNsbcaTrack>();
    public readonly List<float[]> PivotMatrices = new List<float[]>();
    public readonly List<float[]> BasisMatrices = new List<float[]>();
    public string Describe()
    {
        int translated = 0, rotated = 0, scaled = 0, sampled = 0;
        foreach (DqixPortableNsbcaTrack track in Tracks)
        {
            if (track.HasTranslation) translated++;
            if (track.HasRotation) rotated++;
            if (track.HasScale) scaled++;
            if (!track.ConstantTranslation || !track.ConstantRotation || !track.ConstantScale) sampled++;
        }
        return "BCA0: skeletal clip \"" + Name + "\", " + Frames + " frame(s), " + Tracks.Count + " track(s) (" +
            translated + " translated, " + rotated + " rotated, " + scaled + " scaled, " + sampled + " sampled), " +
            PivotMatrices.Count + " pivot matrix(es), " + BasisMatrices.Count + " basis matrix(es).";
    }
    public float[] RotationAt(int frame, int trackIndex)
    {
        DqixPortableNsbcaTrack track = Tracks[trackIndex];
        if (!track.HasRotation) return null;
        int index = track.RotationIndex[frame];
        if (track.RotationIsPivot[frame]) return index >= 0 && index < PivotMatrices.Count ? PivotMatrices[index] : null;
        return index >= 0 && index < BasisMatrices.Count ? BasisMatrices[index] : null;
    }
}
public static class DqixPortableNsbca
{
    public const int MaxBytes = 16777216;
    static void Need(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
    static int U8(byte[] b, int p) { Need(p >= 0 && p < b.Length, "BCA0 read past " + b.Length + " bytes at " + p + "."); return b[p]; }
    static int U16(byte[] b, int p) { Need(p >= 0 && p <= b.Length - 2, "BCA0 read past " + b.Length + " bytes at " + p + " (2-byte field)."); return b[p] | b[p + 1] << 8; }
    static int S16(byte[] b, int p) { return (short)U16(b, p); }
    static uint U32(byte[] b, int p) { Need(p >= 0 && p <= b.Length - 4, "BCA0 read past " + b.Length + " bytes at " + p + " (4-byte field)."); return (uint)(b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24); }
    static int S32(byte[] b, int p) { return (int)U32(b, p); }
    static string Stamp(byte[] b, int p) { Need(p >= 0 && p + 4 <= b.Length, "BCA0 stamp out of range."); return ((char)b[p]).ToString() + ((char)b[p + 1]).ToString() + ((char)b[p + 2]).ToString() + ((char)b[p + 3]).ToString(); }
    static string Ascii(byte[] b, int p, int width)
    {
        Need(p >= 0 && p + width <= b.Length, "BCA0 name field out of range.");
        int length = 0;
        while (length < width && b[p + length] != 0) length++;
        return Encoding.ASCII.GetString(b, p, length);
    }
    static double[] Fill(int frames, double value) { double[] values = new double[frames]; for (int i = 0; i < frames; i++) values[i] = value; return values; }
    static int[] FillInt(int frames, int value) { int[] values = new int[frames]; for (int i = 0; i < frames; i++) values[i] = value; return values; }
    static bool[] FillBool(int frames, bool value) { bool[] values = new bool[frames]; for (int i = 0; i < frames; i++) values[i] = value; return values; }
    static void Range(byte[] b, int start, int size, int anim, int offset, int bytes, string what)
    {
        int at = anim + offset;
        Need(offset >= 0 && at >= start && at + bytes <= start + size, "BCA0 " + what + " samples at " + offset + " (" + bytes + " bytes) leave the section.");
    }
    public static List<DqixPortableNsbcaAnimation> Read(byte[] bytes, string source)
    {
        Need(bytes != null && bytes.Length >= 0x18 && bytes.Length <= MaxBytes, "BCA0: size " + (bytes == null ? 0 : bytes.Length) + " is outside the reader's limit.");
        Need(Stamp(bytes, 0) == "BCA0", "BCA0: stamp is \"" + Stamp(bytes, 0) + "\", not BCA0.");
        Need(U16(bytes, 4) == 0xFEFF, "BCA0: byte order mark is missing.");
        Need(U32(bytes, 8) == (uint)bytes.Length, "BCA0: declared size " + U32(bytes, 8) + " does not match " + bytes.Length + ".");
        int start = (int)U32(bytes, 0x10);
        Need(start >= 0x14 && start + 8 <= bytes.Length, "BCA0: section offset " + start + ".");
        Need(Stamp(bytes, start) == "JNT0", "BCA0: expected section JNT0, found \"" + Stamp(bytes, start) + "\".");
        int size = (int)U32(bytes, start + 4);
        Need(size >= 0x10 && start + size <= bytes.Length, "BCA0: section size " + size + ".");
        int entrySize; int[] offsets; string[] names;
        int count = Dictionary(bytes, start, size, 8, out entrySize, out offsets, out names);
        Need(entrySize == 4, "BCA0: animation dictionary entries are " + entrySize + " bytes, not offsets.");
        Need(count >= 1, "BCA0: the JNT0 section names no animations.");
        List<DqixPortableNsbcaAnimation> animations = new List<DqixPortableNsbcaAnimation>();
        for (int i = 0; i < count; i++) animations.Add(ReadAnimation(bytes, start, size, offsets[i], names[i], source));
        return animations;
    }
    static int Dictionary(byte[] b, int start, int size, int offset, out int entrySize, out int[] offsets, out string[] names)
    {
        int at = start + offset;
        Need(offset >= 0 && offset + 0x0C <= size, "BCA0: dictionary offset " + offset + " outside the section.");
        int count = b[at + 1];
        int total = U16(b, at + 2);
        int data = U16(b, at + 6);
        Need(total >= 0x0C && offset + total <= size, "BCA0: dictionary size " + total + " outside the section.");
        Need(data >= 0x0C && data + 4 <= total, "BCA0: dictionary data offset " + data + ".");
        int info = at + data;
        entrySize = U16(b, info);
        int infoSize = U16(b, info + 2);
        Need(entrySize >= 1 && entrySize <= 0x40 && infoSize >= 4 && data + infoSize <= total, "BCA0: dictionary entry size " + entrySize + ".");
        int entries = info + 4;
        int nameAt = at + data + infoSize;
        Need(entries + count * entrySize <= start + size, "BCA0: dictionary entries leave the section.");
        Need(nameAt + count * 16 <= start + size, "BCA0: dictionary names leave the section.");
        offsets = new int[count];
        names = new string[count];
        for (int i = 0; i < count; i++)
        {
            offsets[i] = entrySize == 4 ? (int)U32(b, entries + i * entrySize) : 0;
            names[i] = Ascii(b, nameAt + i * 16, 16);
        }
        return count;
    }
    static void Matrices(byte[] b, int start, int size, int anim, int pivotAt, int basisAt, int pivotCount, int basisCount, DqixPortableNsbcaAnimation animation)
    {
        Need(pivotAt >= 0 && pivotAt <= basisAt && anim + basisAt <= start + size, "BCA0: matrix blocks (" + pivotAt + ", " + basisAt + ") leave the section.");
        // The pivot table is padded to a 4-byte boundary, so its size is not a clean multiple of six.
        // The number of entries that are actually referenced is exact; that is what gets read.
        int pivots = pivotCount;
        Need(anim + pivotAt + pivots * 6 <= start + size && pivotAt + pivots * 6 <= basisAt, "BCA0: " + pivots + " pivot matrix(es) at " + pivotAt + " overrun their table.");
        for (int i = 0; i < pivots; i++)
        {
            int at = anim + pivotAt + i * 6;
            int flags = U16(b, at);
            double a = S16(b, at + 2) / 4096.0;
            double sigma = S16(b, at + 4) / 4096.0;
            double one = (flags & 0x10) != 0 ? -1 : 1;
            // Decomp ground truth (NSBXX.h PivotMatrix, GetMatrixFromIndex): c is -/+b (sigma), d is -/+a.
            double c = (flags & 0x20) != 0 ? -sigma : sigma;
            double d = (flags & 0x40) != 0 ? -a : a;
            float[] m = new float[9];
            switch (flags & 0xF)
            {
                case 0: m[0] = (float)one; m[4] = (float)a; m[5] = (float)c; m[7] = (float)sigma; m[8] = (float)d; break;
                case 1: m[1] = (float)a; m[2] = (float)c; m[3] = (float)one; m[7] = (float)sigma; m[8] = (float)d; break;
                case 2: m[1] = (float)a; m[2] = (float)c; m[4] = (float)sigma; m[5] = (float)d; m[6] = (float)one; break;
                case 3: m[1] = (float)one; m[3] = (float)a; m[5] = (float)c; m[6] = (float)sigma; m[8] = (float)d; break;
                case 4: m[0] = (float)a; m[2] = (float)c; m[4] = (float)one; m[6] = (float)sigma; m[8] = (float)d; break;
                case 5: m[0] = (float)a; m[2] = (float)c; m[3] = (float)sigma; m[5] = (float)d; m[4] = (float)one; break;
                case 6: m[2] = (float)one; m[3] = (float)a; m[4] = (float)c; m[6] = (float)sigma; m[7] = (float)d; break;
                case 7: m[0] = (float)a; m[1] = (float)c; m[5] = (float)one; m[6] = (float)sigma; m[7] = (float)d; break;
                default: m[0] = (float)a; m[1] = (float)c; m[3] = (float)sigma; m[4] = (float)d; m[8] = (float)one; break;
            }
            animation.PivotMatrices.Add(m);
        }
        int bases = basisCount;
        Need(basisAt >= 0 && anim + basisAt + bases * 10 <= start + size, "BCA0: " + bases + " basis matrix(es) at " + basisAt + " leave the section.");
        for (int i = 0; i < bases; i++)
        {
            int at = anim + basisAt + i * 10;
            // Basis entries are five signed 16-bit words holding 13-bit 1.0.12 values (decomp
            // GetMatrixFromIndex / NSBXX.h BasisMatrix: int16_t data[5]). Rows 0 and 1 come from
            // data[0..4]; entry [1][2] packs five low bits; row 2 is the cross product of rows 0 and 1.
            int[] d = new int[5];
            for (int k = 0; k < 5; k++) d[k] = S16(b, at + k * 2);
            int[] raw = new int[6];
            long run = 0;
            run = run << 3 | (uint)(d[4] & 7);
            for (int k = 0; k < 5; k++)
            {
                raw[k] = d[k] >> 3;
                if (k < 4) run = run << 3 | (uint)(d[k] & 7);
            }
            raw[5] = (short)(run << 3) >> 3;
            double[] m = new double[9];
            for (int k = 0; k < 6; k++) m[k] = raw[k] / 4096.0;
            m[6] = m[1] * m[5] - m[2] * m[4];
            m[7] = m[2] * m[3] - m[0] * m[5];
            m[8] = m[0] * m[4] - m[1] * m[3];
            animation.BasisMatrices.Add(new float[] { (float)m[0], (float)m[3], (float)m[6], (float)m[1], (float)m[4], (float)m[7], (float)m[2], (float)m[5], (float)m[8] });
        }
    }
    static DqixPortableNsbcaAnimation ReadAnimation(byte[] b, int start, int size, int offset, string name, string source)
    {
        int anim = start + offset;
        Need(offset >= 0 && anim + 0x14 <= start + size, "BCA0: animation \"" + name + "\" offset " + offset + " leaves the section.");
        Need(Stamp(b, anim) == "J\0AC", "BCA0: animation \"" + name + "\" stamp is not J.AC.");
        DqixPortableNsbcaAnimation animation = new DqixPortableNsbcaAnimation();
        animation.Source = source; animation.Name = name;
        animation.Frames = U16(b, anim + 4);
        animation.DeclaredTracks = U16(b, anim + 6);
        animation.UnknownHeader = S32(b, anim + 8);
        Need(animation.Frames >= 1 && animation.Frames <= 4096, "BCA0: animation \"" + name + "\" declares " + animation.Frames + " frames.");
        Need(animation.DeclaredTracks >= 1 && animation.DeclaredTracks <= 256, "BCA0: animation \"" + name + "\" declares " + animation.DeclaredTracks + " tracks.");
        int pivotAt = (int)U32(b, anim + 0x0C), basisAt = (int)U32(b, anim + 0x10);
        int[] trackAt = new int[animation.DeclaredTracks];
        for (int i = 0; i < animation.DeclaredTracks; i++)
        {
            trackAt[i] = U16(b, anim + 0x14 + i * 2);
            Need(trackAt[i] >= 0x14 + animation.DeclaredTracks * 2 && anim + trackAt[i] + 4 <= start + size,
                "BCA0: track " + i + " offset " + trackAt[i] + " leaves the animation.");
        }
        int usedPivot = 0, usedBasis = 0;
        for (int i = 0; i < animation.DeclaredTracks; i++)
        {
            DqixPortableNsbcaTrack track = ReadTrack(b, start, size, anim, trackAt[i], i, animation);
            animation.Tracks.Add(track);
            if (!track.HasRotation) continue;
            for (int f = 0; f < track.RotationIndex.Length; f++)
            {
                if (track.RotationIsPivot[f]) { if (track.RotationIndex[f] + 1 > usedPivot) usedPivot = track.RotationIndex[f] + 1; }
                else if (track.RotationIndex[f] + 1 > usedBasis) usedBasis = track.RotationIndex[f] + 1;
            }
        }
        Matrices(b, start, size, anim, pivotAt, basisAt, usedPivot, usedBasis, animation);
        return animation;
    }
    static DqixPortableNsbcaTrack ReadTrack(byte[] b, int start, int size, int anim, int offset, int index, DqixPortableNsbcaAnimation animation)
    {
        int at = anim + offset;
        DqixPortableNsbcaTrack track = new DqixPortableNsbcaTrack();
        track.Index = index;
        track.Flags = U16(b, at);
        track.Target = U8(b, at + 3);
        int flags = track.Flags;
        int cursor = at + 4;
        int frames = animation.Frames;
        if ((flags & 1) != 0) return track;
        track.HasTranslation = ((flags >> 1) & 3) == 0;
        track.ConstantTranslation = (flags & 0x08) != 0 && (flags & 0x10) != 0 && (flags & 0x20) != 0;
        track.HasRotation = ((flags >> 6) & 3) == 0;
        track.ConstantRotation = (flags & 0x100) != 0;
        track.HasScale = ((flags >> 9) & 3) == 0;
        track.ConstantScale = (flags & 0x0800) != 0 && (flags & 0x1000) != 0 && (flags & 0x2000) != 0;
        if (track.HasTranslation)
        {
            track.TranslationX = Axis(b, start, size, anim, ref cursor, frames, (flags & 0x08) != 0, false, "translation X", animation);
            track.TranslationY = Axis(b, start, size, anim, ref cursor, frames, (flags & 0x10) != 0, false, "translation Y", animation);
            track.TranslationZ = Axis(b, start, size, anim, ref cursor, frames, (flags & 0x20) != 0, false, "translation Z", animation);
            if (track.TranslationX == null || track.TranslationY == null || track.TranslationZ == null) track.HasTranslation = false;
        }
        if (track.HasRotation)
        {
            if ((flags & 0x100) != 0)
            {
                int matrix = U16(b, cursor); cursor += 4;
                track.RotationIndex = FillInt(frames, matrix & 0x7FFF);
                track.RotationIsPivot = FillBool(frames, (matrix & 0x8000) != 0);
            }
            else
            {
                RotationCurve(b, start, size, anim, ref cursor, animation, out track.RotationIndex, out track.RotationIsPivot);
                if (track.RotationIndex == null) track.HasRotation = false;
            }
        }
        if (track.HasScale)
        {
            track.ScaleX = Axis(b, start, size, anim, ref cursor, frames, (flags & 0x0800) != 0, true, "scale X", animation);
            track.ScaleY = Axis(b, start, size, anim, ref cursor, frames, (flags & 0x1000) != 0, true, "scale Y", animation);
            track.ScaleZ = Axis(b, start, size, anim, ref cursor, frames, (flags & 0x2000) != 0, true, "scale Z", animation);
            if (track.ScaleX == null || track.ScaleY == null || track.ScaleZ == null) track.HasScale = false;
        }
        return track;
    }
    static double[] Axis(byte[] b, int start, int size, int anim, ref int cursor, int frames, bool constant, bool scale, string what, DqixPortableNsbcaAnimation animation)
    {
        if (constant)
        {
            double value = S32(b, cursor) / 4096.0;
            cursor += scale ? 8 : 4;
            return Fill(frames, value);
        }
        int frameInfo = S32(b, cursor); cursor += 4;
        int offset = S32(b, cursor); cursor += 4;
        int begin = frameInfo & 0xFFFF;
        int end = (frameInfo >> 16) & 0xFFF;
        int width = (frameInfo >> 28) & 3;
        int rate = 1 << ((frameInfo >> 30) & 3);
        if (begin >= end)
        {
            if (animation != null && !animation.ConverterRejected)
            {
                animation.ConverterRejected = true;
                animation.ConverterRejectReason = "sampled " + what + " curve has start_frame " + begin + " >= end_frame " + end + " (apicula rejects the animation)";
            }
            return null;
        }
        Need(end <= frames, "BCA0: " + what + " curve range " + begin + ".." + end + " leaves " + frames + " frames.");
        int count = (end - begin + rate - 1) / rate;
        int sampleBytes = scale ? (width == 0 ? 8 : 4) : (width == 0 ? 4 : 2);
        Range(b, start, size, anim, offset, count * sampleBytes, what);
        double[] values = new double[frames];
        for (int i = 0; i < count; i++)
        {
            double value = width == 0 ? S32(b, anim + offset + i * sampleBytes) / 4096.0 : S16(b, anim + offset + i * sampleBytes) / 4096.0;
            int from = begin + i * rate;
            int to = Math.Min(frames, from + rate);
            for (int f = from; f < to; f++) values[f] = value;
        }
        for (int f = 0; f < begin && f < frames; f++) values[f] = values[begin];
        for (int f = end; f < frames; f++) values[f] = values[end - 1];
        return values;
    }
    static void RotationCurve(byte[] b, int start, int size, int anim, ref int cursor, DqixPortableNsbcaAnimation animation, out int[] indices, out bool[] pivot)
    {
        int frameInfo = S32(b, cursor); cursor += 4;
        int offset = S32(b, cursor); cursor += 4;
        int begin = frameInfo & 0xFFFF;
        int end = (frameInfo >> 16) & 0xFFF;
        int rate = 1 << ((frameInfo >> 30) & 3);
        if (begin >= end)
        {
            if (!animation.ConverterRejected)
            {
                animation.ConverterRejected = true;
                animation.ConverterRejectReason = "sampled rotation curve has start_frame " + begin + " >= end_frame " + end + " (apicula rejects the animation)";
            }
            indices = null; pivot = null; return;
        }
        Need(end <= animation.Frames, "BCA0: rotation curve range " + begin + ".." + end + " leaves " + animation.Frames + " frames.");
        int count = (end - begin + rate - 1) / rate;
        Range(b, start, size, anim, offset, count * 2, "rotation");
        indices = new int[animation.Frames];
        pivot = new bool[animation.Frames];
        for (int i = 0; i < count; i++)
        {
            int value = U16(b, anim + offset + i * 2);
            int from = begin + i * rate;
            int to = Math.Min(animation.Frames, from + rate);
            for (int f = from; f < to; f++) { indices[f] = value & 0x7FFF; pivot[f] = (value & 0x8000) != 0; }
        }
        for (int f = 0; f < begin && f < animation.Frames; f++) { indices[f] = indices[begin]; pivot[f] = pivot[begin]; }
        for (int f = end; f < animation.Frames; f++) { indices[f] = indices[end - 1]; pivot[f] = pivot[end - 1]; }
    }
    public static string Describe(List<DqixPortableNsbcaAnimation> animations)
    {
        if (animations == null || animations.Count == 0) return "BCA0: no animations.";
        if (animations.Count == 1) return animations[0].Describe();
        int frames = 0, tracks = 0;
        foreach (DqixPortableNsbcaAnimation animation in animations) { frames += animation.Frames; tracks += animation.Tracks.Count; }
        return "BCA0: " + animations.Count + " skeletal clip(s), " + frames + " frame(s) in total, " + tracks + " track(s); first is \"" + animations[0].Name + "\".";
    }
    static string Array(double[] values)
    {
        StringBuilder text = new StringBuilder("[");
        for (int i = 0; i < values.Length; i++) { if (i > 0) text.Append(","); text.Append(values[i].ToString("0.#########", CultureInfo.InvariantCulture)); }
        return text.Append(']').ToString();
    }
    static string Escape(string value) { return (value ?? "").Replace("\\", "\\\\").Replace("\"", "\\\""); }
    public static string ToJson(List<DqixPortableNsbcaAnimation> animations)
    {
        StringBuilder json = new StringBuilder();
        json.Append("{\"kind\":\"nsbca\",\"animations\":[");
        for (int a = 0; a < animations.Count; a++)
        {
            DqixPortableNsbcaAnimation animation = animations[a];
            if (a > 0) json.Append(",");
            json.Append("{\"name\":\"").Append(Escape(animation.Name)).Append("\",\"frames\":").Append(animation.Frames)
                .Append(",\"pivotMatrices\":").Append(animation.PivotMatrices.Count)
                .Append(",\"basisMatrices\":").Append(animation.BasisMatrices.Count)
                .Append(",\"tracks\":[");
            for (int t = 0; t < animation.Tracks.Count; t++)
            {
                DqixPortableNsbcaTrack track = animation.Tracks[t];
                if (t > 0) json.Append(",");
                json.Append("{\"index\":").Append(track.Index).Append(",\"target\":").Append(track.Target)
                    .Append(",\"flags\":").Append(track.Flags)
                    .Append(",\"translation\":").Append(track.HasTranslation ? "true" : "false")
                    .Append(",\"rotation\":").Append(track.HasRotation ? "true" : "false")
                    .Append(",\"scale\":").Append(track.HasScale ? "true" : "false");
                if (track.HasTranslation)
                    json.Append(",\"translationX\":").Append(Array(track.TranslationX))
                        .Append(",\"translationY\":").Append(Array(track.TranslationY))
                        .Append(",\"translationZ\":").Append(Array(track.TranslationZ));
                if (track.HasScale)
                    json.Append(",\"scaleX\":").Append(Array(track.ScaleX)).Append(",\"scaleY\":").Append(Array(track.ScaleY)).Append(",\"scaleZ\":").Append(Array(track.ScaleZ));
                if (track.HasRotation)
                {
                    json.Append(",\"rotationPerFrame\":[");
                    for (int f = 0; f < animation.Frames; f++)
                    {
                        if (f > 0) json.Append(",");
                        float[] m = animation.RotationAt(f, t);
                        json.Append('[');
                        if (m == null) json.Append("null");
                        else for (int k = 0; k < 9; k++) { if (k > 0) json.Append(","); json.Append(m[k].ToString("0.#########", CultureInfo.InvariantCulture)); }
                        json.Append(']');
                    }
                    json.Append(']');
                }
                json.Append('}');
            }
            json.Append("]}");
        }
        return json.Append("]}").ToString();
    }
}
// Applying a clip to a model. A track drives one bone by index, so the pose is a pure function of
// the clip's frame and the model's rest transforms: bone local transform = track translation,
// rotation and scale where the clip has them, the model's own rest values where it does not. World
// transforms compose parent-first, with parent scale applied to the child's local translation, and
// a joint's position is the translation of its world transform.
//
// What this does NOT do: it does not deform the mesh. DQIX binds shape vertices to bones through
// node weights (SBC/NODEMIX) that this reader only partly parses, so vertex skinning is not applied
// and is not claimed. What moves here is the skeleton the clip actually animates, which is enough
// to show that a chosen clip does something measurable and to export it for a real rig.
