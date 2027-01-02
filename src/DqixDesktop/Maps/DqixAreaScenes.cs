using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Media.Media3D;
using Point = System.Windows.Point;
using Forms = System.Windows.Forms;

// Scene-scoped inspection, not texture admission or replacement export. Source reference:
// dqix-decomp 0b28ea8118a11dec15116562829e2c09aa3bcc5f, Resource/Script.cpp,
// UnpackMapAMDJ.cpp, func_0201ec00/edf0.cpp, InitializeZoneResourceTree.cpp.
public static class DqixAreaScenes
{
    public const string Version = "dqix-area-scene-1";
    // Map scene raster options use the same face rule as the main preview: single-sided parts cull
    // back faces and double-sided parts render both faces. Explicit so tests can check the rule.
    public static DqixModelRasterOptions SceneRasterOptions(bool supersample)
    {
        return new DqixModelRasterOptions { TwoSided = false, HonorDoubleSided = true, Supersample = supersample ? 2 : 1 };
    }
    public sealed class Instruction
    {
        public int Opcode;
        public object[] Args;
        public int Int(int i) { Need(i < Args.Length && Args[i] is int, "Expected integer scene argument."); return (int)Args[i]; }
        public string Text(int i) { Need(i < Args.Length && Args[i] is string, "Expected string scene argument."); return (string)Args[i]; }
        public double Number(int i)
        {
            Need(i < Args.Length && (Args[i] is double || Args[i] is int), "Expected numeric scene argument.");
            double n = Convert.ToDouble(Args[i]); Need(!Double.IsNaN(n) && !Double.IsInfinity(n) && Math.Abs(n) <= 1000000, "Scene numeric limit."); return n;
        }
    }
    public sealed class PatternKey { public int Frame; public string Texture, Palette; }
    public sealed class PatternTrack
    {
        public string Material;
        public readonly List<PatternKey> Keys = new List<PatternKey>();
        public PatternKey Sample(int frame)
        {
            Need(Keys.Count > 0, "Empty pattern track.");
            var key = Keys[0]; foreach (var next in Keys) { if (next.Frame > frame) break; key = next; } return key;
        }
    }
    public sealed class Pattern
    {
        public string Name; public int Frames;
        public readonly List<PatternTrack> Tracks = new List<PatternTrack>();
    }
    public sealed class MaterialTrack
    {
        public string ClipName;
        public string Material;
        public int Frames;
        public int[][] Channels;
        public bool UV;
        public int Value(int channel, long frame) { return Channels[channel][(int)(frame % Frames)]; }
    }
    // Native SDK MAT/MAM samplers, including constant, full-rate, half-rate,
    // quarter-rate and trailing samples. References: sdk_o2/Graphics/NSBXX/{MAT,MAM}.cpp.
    public static int SampleIndex(uint metadata, int frame, out int next, out int weight, out int divisor)
    {
        int step = (metadata & 0xc0000000) == 0 ? 1 : (metadata & 0x40000000) != 0 ? 2 : 4;
        int end = (int)(metadata & 65535), rem = frame % step;
        int index = frame / step; next = index; weight = 0; divisor = step;
        if (rem != 0)
        {
            if (frame > end) index = next = end / step + rem;
            else { next = index + 1; weight = rem; }
        }
        return index;
    }
    static int Scalar(byte[] b, int clip, uint metadata, int offset, int frame, bool rotation)
    {
        if ((metadata & 0x20000000) != 0) return offset;
        int next, weight, divisor; int index = SampleIndex(metadata, frame, out next, out weight, out divisor);
        bool shortValue = !rotation && (metadata & 0x10000000) != 0;
        Func<int, int> read = i => shortValue ? (short)U16(b, checked(clip + offset + i * 2)) : I32(b, checked(clip + offset + i * 4));
        int a = read(index); if (weight == 0) return a; int z = read(next);
        if (!rotation) return (int)(((long)a * (divisor - weight) + (long)z * weight) >> (divisor == 2 ? 1 : 2));
        int sin = ((short)a * (divisor - weight) + (short)z * weight) >> (divisor == 2 ? 1 : 2);
        int cos = ((short)(a >> 16) * (divisor - weight) + (short)(z >> 16) * weight) >> (divisor == 2 ? 1 : 2);
        return (ushort)sin | cos << 16;
    }
    static int ColorSample(byte[] b, int clip, uint metadata, int frame, bool alpha)
    {
        if ((metadata & 0x20000000) != 0) return (int)(metadata & 65535);
        uint sampling = (metadata & 0xc0000000) | ((metadata >> 16) & 8191);
        int next, weight, divisor; int index = SampleIndex(sampling, frame, out next, out weight, out divisor);
        int offset = checked(clip + (int)(metadata & 65535));
        Func<int, int> read = i => { int at = checked(offset + i * (alpha ? 1 : 2)); Range(b, at, alpha ? 1 : 2); return alpha ? b[at] : U16(b, at); };
        int a = read(index); if (weight == 0) return a; int z = read(next);
        if (alpha) return (a * (divisor - weight) + z * weight) / divisor;
        return ((((a & 0x7c1f) * (divisor - weight) + (z & 0x7c1f) * weight) / divisor) & 0x7c1f) |
            ((((a & 0x3e0) * (divisor - weight) + (z & 0x3e0) * weight) / divisor) & 0x3e0);
    }
    public static List<MaterialTrack> ReadMaterialTracks(byte[] b, bool uv)
    {
        Native(b, uv ? "BTA0" : "BMA0"); Need(U16(b, 12) == 16 && U16(b, 14) == 1, "Unsupported material animation sections.");
        int block = Offset(b, 16); Range(b, block, 8);
        Need(Encoding.ASCII.GetString(b, block, 4) == (uv ? "SRT0" : "MAT0"), "Invalid material animation section.");
        var clips = Dictionary(b, block + 8, 4); var result = new List<MaterialTrack>(); long budget = 0;
        for (int c = 0; c < clips.Count; c++)
        {
            int clip = checked(block + Offset(b, clips.Data + c * 4)); int frames = U16(b, clip + 4);
            string clipName = DisplayName(b, clips.Names + c * 16);
            Need(frames > 0, "Empty material animation."); var tracks = Dictionary(b, clip + 8, uv ? 40 : 20);
            budget += (long)tracks.Count * frames * 5; Need(budget <= 4194304, "Material animation sample limit.");
            for (int t = 0; t < tracks.Count; t++)
            {
                var track = new MaterialTrack { ClipName = clipName, Material = DisplayName(b, tracks.Names + t * 16), Frames = frames, UV = uv, Channels = new int[5][] };
                for (int channel = 0; channel < 5; channel++)
                {
                    int at = tracks.Data + t * (uv ? 40 : 20) + channel * (uv ? 8 : 4);
                    uint meta = unchecked((uint)I32(b, at)); int offset = uv ? I32(b, at + 4) : 0;
                    track.Channels[channel] = new int[frames];
                    for (int f = 0; f < frames; f++) track.Channels[channel][f] = uv ? Scalar(b, clip, meta, offset, f, channel == 2) : ColorSample(b, clip, meta, f, channel == 4);
                }
                result.Add(track);
            }
        }
        return result;
    }
    public sealed class Member
    {
        public string Name, StoredHash, NativeHash;
        public int Index, Offset, StoredLength;
        public byte[] Data;
    }
    public sealed class Archive
    {
        public string Path, SHA256;
        public readonly Dictionary<string, Member> Members = new Dictionary<string, Member>(StringComparer.Ordinal);
    }
    static void Need(bool valid, string error) { if (!valid) throw new InvalidDataException(error); }
    static void Range(byte[] b, int p, int n) { Need(p >= 0 && n >= 0 && p <= b.Length - n, "Truncated area data."); }
    static int U16(byte[] b, int p) { Range(b, p, 2); return b[p] | b[p + 1] << 8; }
    static int I32(byte[] b, int p) { Range(b, p, 4); return BitConverter.ToInt32(b, p); }
    static int Offset(byte[] b, int p) { int n = I32(b, p); Need(n >= 0, "Invalid area offset/count."); return n; }
    static string DisplayName(byte[] b, int p)
    {
        byte[] copy = new byte[16]; Buffer.BlockCopy(b, p, copy, 0, 16); return DqixTextureEvidence.DisplayName(copy);
    }
    // Cross-area fallback. The game's own zone chain loads only this area's AMBL banks, so a
    // missing name is never resolved by a build-wide name search. Jay's 2026-12-23 decisions allow:
    // 1. identical copies: exact name in >=2 independent area banks, every carrier with identical
    //    stored texture content and identical decoded image for the material palette;
    // 2. unique exact-name carrier: the exact name occurs in exactly one of the indexed area banks,
    //    the model's material record names that exact texture and palette, its material name or
    //    the area's .dat layout code matches the carrier, and the carrier's stored texture and
    //    palette form a complete valid decoded image;
    // 3. differing copies: two or more complete real carriers with differing identities become a
    //    contextual selector; the first version listed by ordinal source is the default until a
    //    choice is made. No guessed name, nearest match, or incomplete carrier is used.
    public const string CrossAreaLabelPrefix = "cross-area identical-copy fallback";
    public const string CrossAreaUniqueLabelPrefix = "cross-area unique-copy fallback";
    public const string CrossAreaChoiceLabelPrefix = "cross-area differing-copy selection";
    public sealed class CrossAreaCandidate
    {
        public string Source, TextureIdentity, ImageIdentity;
        public bool Complete, Reference;
    }
    public sealed class CrossAreaResult
    {
        public string Label, Reason, Source;
        public bool Bound { get { return !String.IsNullOrEmpty(Label); } }
    }
    // One real version of a differing exact-name texture. The source is the first carrier bank
    // in ordinal order inside the version group; Banks lists every identical carrier bank.
    public sealed class TextureVersionOption
    {
        public string Texture, Palette, Source, TextureIdentity, ImageIdentity, PreviewPath;
        public int VersionIndex, VersionCount, BankCount;
        public readonly List<string> Banks = new List<string>();
    }
    sealed class CrossAreaCarrier { public string Source, ArchivePath, MemberName; }
    sealed class CrossAreaProvedCarrier
    {
        public CrossAreaCarrier Carrier;
        public CrossAreaCandidate Candidate;
        public DqixTextureEvidence.Resource Resource;
        public DqixTextureEvidence.Texture Texture;
        public DqixTextureEvidence.Palette Palette;
    }
    sealed class CrossAreaIndex
    {
        public int Archives, Banks;
        public readonly Dictionary<string, List<CrossAreaCarrier>> Textures = new Dictionary<string, List<CrossAreaCarrier>>(StringComparer.Ordinal);
    }
    static readonly object CrossAreaIndexLock = new object();
    static readonly Dictionary<string, CrossAreaIndex> CrossAreaIndexCache = new Dictionary<string, CrossAreaIndex>(StringComparer.OrdinalIgnoreCase);
    static readonly System.Reflection.MethodInfo ReadCoreMethod = typeof(DqixTextureEvidence).GetMethod("ReadCore", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic, null, new[] { typeof(byte[]), typeof(bool) }, null);
    static CrossAreaIndex CrossAreaIndexFor(string map, CancellationToken token)
    {
        string key = System.IO.Path.GetFullPath(map);
        lock (CrossAreaIndexLock)
        {
            CrossAreaIndex cached;
            if (CrossAreaIndexCache.TryGetValue(key, out cached)) return cached;
        }
        CrossAreaIndex index = new CrossAreaIndex();
        string[] paths = Directory.GetFiles(map, "*.ambl", SearchOption.TopDirectoryOnly);
        Array.Sort(paths, StringComparer.OrdinalIgnoreCase);
        foreach (string path in paths)
        {
            token.ThrowIfCancellationRequested();
            Archive archive;
            try { archive = ReadArchive(path, token); }
            catch (InvalidDataException) { continue; }
            catch (IOException) { continue; }
            index.Archives++;
            string area = System.IO.Path.GetFileNameWithoutExtension(path);
            foreach (Member member in archive.Members.Values)
            {
                if (!member.Name.EndsWith(".nsbtx", StringComparison.Ordinal)) continue;
                DqixTextureEvidence.Resource resource;
                try { resource = (DqixTextureEvidence.Resource)ReadCoreMethod.Invoke(null, new object[] { member.Data, true }); }
                catch (Exception error) { if (error is OperationCanceledException) throw; continue; }
                index.Banks++;
                string source = area + "/" + member.Name;
                foreach (DqixTextureEvidence.Texture texture in resource.Textures)
                {
                    string name = DqixTextureEvidence.DisplayName(texture.NameBytes);
                    if (String.IsNullOrEmpty(name)) continue;
                    List<CrossAreaCarrier> list;
                    if (!index.Textures.TryGetValue(name, out list)) { list = new List<CrossAreaCarrier>(); index.Textures[name] = list; }
                    if (list.Exists(c => String.Equals(c.Source, source, StringComparison.OrdinalIgnoreCase))) continue;
                    list.Add(new CrossAreaCarrier { Source = source, ArchivePath = path, MemberName = member.Name });
                }
            }
        }
        lock (CrossAreaIndexLock)
        {
            CrossAreaIndex existing;
            if (CrossAreaIndexCache.TryGetValue(key, out existing)) return existing;
            CrossAreaIndexCache[key] = index;
        }
        return index;
    }
    public static CrossAreaResult CrossAreaBinding(string texture, string palette, CrossAreaCandidate[] candidates)
    {
        CrossAreaResult result = new CrossAreaResult();
        if (candidates == null || candidates.Length == 0)
        {
            result.Reason = "no area archive bank carries " + texture;
            return result;
        }
        if (candidates.Length == 1)
        {
            CrossAreaCandidate one = candidates[0];
            string only = one == null || String.IsNullOrEmpty(one.Source) ? "unknown bank" : one.Source;
            if (one == null || String.IsNullOrEmpty(one.Source) || String.IsNullOrEmpty(one.TextureIdentity) || String.IsNullOrEmpty(one.ImageIdentity) || !one.Complete)
            {
                result.Reason = "only one area bank carries " + texture + " (" + only + "); its texture/palette is not a complete valid decoded texture";
                return result;
            }
            if (!one.Reference)
            {
                result.Reason = "only one area bank carries " + texture + " (" + only + "); its material or layout reference does not match the carrier";
                return result;
            }
            result.Source = only;
            result.Label = CrossAreaUniqueLabelPrefix + ": " + only;
            return result;
        }
        string source = null, textureId = null, imageId = null;
        foreach (CrossAreaCandidate candidate in candidates)
        {
            if (candidate == null || String.IsNullOrEmpty(candidate.Source) || String.IsNullOrEmpty(candidate.TextureIdentity) || String.IsNullOrEmpty(candidate.ImageIdentity))
            {
                result.Reason = "an area bank cannot supply the same texture and palette for " + texture + (String.IsNullOrEmpty(palette) ? "" : "/" + palette);
                return result;
            }
            if (textureId == null)
            {
                textureId = candidate.TextureIdentity;
                imageId = candidate.ImageIdentity;
                source = candidate.Source;
                continue;
            }
            if (!String.Equals(textureId, candidate.TextureIdentity, StringComparison.Ordinal))
            {
                result.Reason = "area banks carry different texture bytes for " + texture;
                return result;
            }
            if (!String.Equals(imageId, candidate.ImageIdentity, StringComparison.Ordinal))
            {
                result.Reason = "area banks carry different palette or image bytes for " + texture + (String.IsNullOrEmpty(palette) ? "" : "/" + palette);
                return result;
            }
            if (String.CompareOrdinal(candidate.Source, source) < 0) source = candidate.Source;
        }
        result.Source = source;
        result.Label = CrossAreaLabelPrefix + " (" + candidates.Length + " identical banks): " + source;
        return result;
    }
    // Reads the area's single .dat layout map code (opcode 0x68), if it is unambiguous. Used only
    // as one of the single-carrier proof references; absence is not itself a refusal.
    static string ReadLayoutCode(Archive ambl)
    {
        int datMembers = 0, codes = 0;
        string code = null;
        foreach (Member member in ambl.Members.Values)
        {
            if (!member.Name.EndsWith(".dat", StringComparison.Ordinal)) continue;
            datMembers++;
            if (datMembers != 1) return null;
            List<Instruction> script;
            try { script = ReadScript(member.Data); }
            catch (InvalidDataException) { return null; }
            foreach (Instruction instruction in script)
            {
                if (instruction.Opcode != 0x68) continue;
                if (instruction.Args == null || instruction.Args.Length < 1 || !(instruction.Args[0] is string)) return null;
                string value = (string)instruction.Args[0];
                if (String.IsNullOrEmpty(value) || !value.All(c => Char.IsLetterOrDigit(c) || c == '_')) return null;
                if (code != null && !String.Equals(code, value, StringComparison.Ordinal)) return null;
                code = value; codes++;
            }
        }
        return datMembers == 1 && codes == 1 ? code : null;
    }
    static bool ReferenceMatch(string materialName, string layoutCode, string texture, string source)
    {
        if (!String.IsNullOrEmpty(materialName) && materialName.IndexOf(texture, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        if (String.IsNullOrEmpty(layoutCode) || String.IsNullOrEmpty(source)) return false;
        string area = source.Split('/')[0];
        return area.StartsWith(layoutCode, StringComparison.OrdinalIgnoreCase);
    }
    static bool SaveVersionPreview(DqixTextureEvidence.Texture texture, DqixTextureEvidence.Palette palette, string folder, string textureName, int versionNumber, out string path)
    {
        path = null;
        if (folder == null || texture == null) return false;
        string safe = new string(textureName.Select(c => Char.IsLetterOrDigit(c) || c == '_' ? c : '_').ToArray());
        string file = System.IO.Path.Combine(folder, "texture-version-" + safe + "-" + versionNumber.ToString() + ".png");
        try
        {
            using (Bitmap full = DqixTextureEvidence.Decode(texture, palette))
            using (Bitmap small = new Bitmap(40, 40, PixelFormat.Format32bppArgb))
            using (Graphics graphics = Graphics.FromImage(small))
            {
                graphics.Clear(Color.Transparent);
                graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                double scale = Math.Min(40.0 / full.Width, 40.0 / full.Height);
                int w = Math.Max(1, (int)Math.Round(full.Width * scale));
                int h = Math.Max(1, (int)Math.Round(full.Height * scale));
                using (var attributes = new ImageAttributes())
                {
                    // Keep the native palette colours exact; nearest-neighbour alone is enough for the preview.
                    graphics.DrawImage(full, new Rectangle((40 - w) / 2, (40 - h) / 2, w, h));
                }
                small.Save(file, ImageFormat.Png);
            }
            path = file;
            return true;
        }
        catch (Exception error)
        {
            if (error is OperationCanceledException) throw;
            return false;
        }
    }
    // Per-map chosen differing versions for the existing export delegates. The map panel sets the
    // current choice before an export and clears it on dispose; direct export tests can also pass an
    // explicit dictionary to the overload that takes one.
    static readonly object ExportChoiceLock = new object();
    static readonly Dictionary<string, Dictionary<string, string>> ExportChoicesByArea = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
    public static void SetExportTextureChoice(string area, string texture, string source)
    {
        if (String.IsNullOrEmpty(area) || String.IsNullOrEmpty(texture) || String.IsNullOrEmpty(source)) return;
        lock (ExportChoiceLock)
        {
            Dictionary<string, string> map;
            if (!ExportChoicesByArea.TryGetValue(area, out map)) { map = new Dictionary<string, string>(StringComparer.Ordinal); ExportChoicesByArea[area] = map; }
            map[texture] = source;
        }
    }
    public static void ClearExportTextureChoices(string area)
    {
        if (String.IsNullOrEmpty(area)) return;
        lock (ExportChoiceLock) ExportChoicesByArea.Remove(area);
    }
    public static IDictionary<string, string> ExportTextureChoices(string area)
    {
        if (String.IsNullOrEmpty(area)) return null;
        lock (ExportChoiceLock)
        {
            Dictionary<string, string> map;
            if (!ExportChoicesByArea.TryGetValue(area, out map) || map.Count == 0) return null;
            return new Dictionary<string, string>(map, StringComparer.Ordinal);
        }
    }
    static string ImageIdentity(DqixTextureEvidence.Texture texture, DqixTextureEvidence.Palette palette)
    {
        if (texture == null) return null;
        using (Bitmap bitmap = DqixTextureEvidence.Decode(texture, palette))
        {
            try
            {
                BitmapData data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try
                {
                    using (var sha = System.Security.Cryptography.SHA256.Create())
                    {
                        byte[] header = new byte[8];
                        Buffer.BlockCopy(BitConverter.GetBytes(bitmap.Width), 0, header, 0, 4);
                        Buffer.BlockCopy(BitConverter.GetBytes(bitmap.Height), 0, header, 4, 4);
                        sha.TransformBlock(header, 0, header.Length, header, 0);
                        byte[] row = new byte[bitmap.Width * 4];
                        for (int y = 0; y < bitmap.Height; y++)
                        {
                            System.Runtime.InteropServices.Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, row.Length);
                            sha.TransformBlock(row, 0, row.Length, row, 0);
                        }
                        sha.TransformFinalBlock(new byte[0], 0, 0);
                        return BitConverter.ToString(sha.Hash).Replace("-", "");
                    }
                }
                finally { bitmap.UnlockBits(data); }
            }
            finally { bitmap.Dispose(); }
        }
    }
    static Donor TryCrossAreaDonor(string map, string texture, string palette, string materialName, string layoutCode,
        IDictionary<string, string> choices, List<TextureVersionOption> versionOptions, Dictionary<string, string> versionSelection, string previewFolder,
        HashSet<string> ownTextures, List<Donor> donors,
        Dictionary<string, Archive> archives, Dictionary<string, DqixTextureEvidence.Resource> resources,
        Dictionary<string, string> refusals, Dictionary<string, Donor> bound, StringBuilder evidence,
        CancellationToken token, out string refusal)
    {
        refusal = null;
        if (String.IsNullOrEmpty(texture) || ownTextures == null || ownTextures.Contains(texture)) return null;
        string key = texture + "\0" + palette;
        string prior;
        if (refusals.TryGetValue(key, out prior)) { refusal = prior; return null; }
        Donor known;
        if (bound.TryGetValue(key, out known))
        {
            if (!donors.Contains(known)) donors.Add(known);
            return known;
        }
        CrossAreaIndex index = CrossAreaIndexFor(map, token);
        List<CrossAreaCarrier> carriers;
        if (!index.Textures.TryGetValue(texture, out carriers) || carriers.Count == 0)
        {
            refusal = "no area archive bank carries " + texture + " (" + index.Archives + " .ambl archives, " + index.Banks + " banks searched)";
            refusals[key] = refusal;
            return null;
        }
        List<CrossAreaCarrier> ordered = carriers.OrderBy(c => c.Source, StringComparer.Ordinal).ToList();
        CrossAreaCandidate[] candidates = new CrossAreaCandidate[ordered.Count];
        List<CrossAreaProvedCarrier> proved = new List<CrossAreaProvedCarrier>();
        for (int i = 0; i < ordered.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            CrossAreaCarrier carrier = ordered[i];
            DqixTextureEvidence.Resource resource = null;
            if (!resources.TryGetValue(carrier.Source, out resource))
            {
                Archive archive = null;
                if (!archives.TryGetValue(carrier.ArchivePath, out archive))
                {
                    try { archive = ReadArchive(carrier.ArchivePath, token); }
                    catch (InvalidDataException) { archive = null; }
                    catch (IOException) { archive = null; }
                    if (archive != null) archives[carrier.ArchivePath] = archive;
                }
                if (archive != null)
                {
                    Member member;
                    if (archive.Members.TryGetValue(carrier.MemberName, out member))
                    {
                        try { resource = (DqixTextureEvidence.Resource)ReadCoreMethod.Invoke(null, new object[] { member.Data, true }); }
                        catch (Exception error) { if (error is OperationCanceledException) throw; resource = null; }
                        if (resource != null) resources[carrier.Source] = resource;
                    }
                }
            }
            if (resource == null) continue;
            DqixTextureEvidence.Texture foundTexture = null;
            int textureCount = 0;
            foreach (DqixTextureEvidence.Texture textureEntry in resource.Textures)
                if (String.Equals(DqixTextureEvidence.DisplayName(textureEntry.NameBytes), texture, StringComparison.Ordinal)) { foundTexture = textureEntry; textureCount++; }
            DqixTextureEvidence.Palette foundPalette = null;
            int paletteCount = 0;
            if (!String.IsNullOrEmpty(palette))
                foreach (DqixTextureEvidence.Palette paletteEntry in resource.Palettes)
                    if (String.Equals(DqixTextureEvidence.DisplayName(paletteEntry.NameBytes), palette, StringComparison.Ordinal)) { foundPalette = paletteEntry; paletteCount++; }
            CrossAreaCandidate candidate = new CrossAreaCandidate { Source = carrier.Source };
            if (textureCount == 1 && foundTexture != null &&
                (String.IsNullOrEmpty(palette) ? foundTexture.Format == 7 : paletteCount == 1 && foundPalette != null))
            {
                candidate.TextureIdentity = DqixTextureEvidence.ContentIdentity(foundTexture);
                try { candidate.ImageIdentity = ImageIdentity(foundTexture, foundPalette); }
                catch (InvalidDataException) { candidate.ImageIdentity = null; }
                catch (ArgumentException) { candidate.ImageIdentity = null; }
                candidate.Complete = !String.IsNullOrEmpty(candidate.ImageIdentity) && foundTexture.Width > 0 && foundTexture.Height > 0 && foundTexture.Format > 0 && foundTexture.Format <= 7;
                candidate.Reference = ReferenceMatch(materialName, layoutCode, texture, carrier.Source);
                if (candidate.Complete) proved.Add(new CrossAreaProvedCarrier { Carrier = carrier, Candidate = candidate, Resource = resource, Texture = foundTexture, Palette = foundPalette });
            }
            candidates[i] = candidate;
        }
        CrossAreaResult decision = null;
        List<TextureVersionOption> options = null;
        bool allComplete = candidates.All(c => c != null && c.Complete && !String.IsNullOrEmpty(c.TextureIdentity) && !String.IsNullOrEmpty(c.ImageIdentity));
        if (ordered.Count == 1)
        {
            decision = CrossAreaBinding(texture, palette, candidates);
        }
        else
        {
            bool allSame = allComplete;
            foreach (CrossAreaCandidate candidate in candidates)
                if (!String.Equals(candidate.TextureIdentity, candidates[0].TextureIdentity, StringComparison.Ordinal) ||
                    !String.Equals(candidate.ImageIdentity, candidates[0].ImageIdentity, StringComparison.Ordinal)) { allSame = false; break; }
            if (allSame)
            {
                decision = CrossAreaBinding(texture, palette, candidates);
            }
            else if (allComplete)
            {
                // Differing real carriers: group complete carriers by exact texture and decoded image
                // identity. ordered is sorted by ordinal source, so each group's first carrier is its
                // minimum source and the groups are already in deterministic ordinal order.
                List<string> groupKeys = new List<string>();
                Dictionary<string, List<CrossAreaProvedCarrier>> groups = new Dictionary<string, List<CrossAreaProvedCarrier>>(StringComparer.Ordinal);
                foreach (CrossAreaProvedCarrier item in proved)
                {
                    // proved follows `ordered` because only proved carriers are appended in order.
                    string gk = item.Candidate.TextureIdentity + "\0" + item.Candidate.ImageIdentity;
                    List<CrossAreaProvedCarrier> list;
                    if (!groups.TryGetValue(gk, out list)) { list = new List<CrossAreaProvedCarrier>(); groups[gk] = list; groupKeys.Add(gk); }
                    list.Add(item);
                }
                if (groupKeys.Count > 1)
                {
                    options = new List<TextureVersionOption>();
                    for (int gi = 0; gi < groupKeys.Count; gi++)
                    {
                        List<CrossAreaProvedCarrier> list = groups[groupKeys[gi]];
                        TextureVersionOption option = new TextureVersionOption
                        {
                            Texture = texture, Palette = palette, Source = list[0].Carrier.Source,
                            TextureIdentity = list[0].Candidate.TextureIdentity, ImageIdentity = list[0].Candidate.ImageIdentity,
                            VersionIndex = gi + 1, VersionCount = groupKeys.Count, BankCount = list.Count
                        };
                        foreach (CrossAreaProvedCarrier item in list) option.Banks.Add(item.Carrier.Source);
                        string previewPath;
                        SaveVersionPreview(list[0].Texture, list[0].Palette, previewFolder, texture, gi + 1, out previewPath);
                        option.PreviewPath = previewPath;
                        options.Add(option);
                    }
                    string requested = null;
                    if (choices != null) choices.TryGetValue(texture, out requested);
                    TextureVersionOption chosenOption = options[0];
                    if (!String.IsNullOrEmpty(requested))
                    {
                        foreach (TextureVersionOption option in options)
                            if (String.Equals(option.Source, requested, StringComparison.OrdinalIgnoreCase) || option.Banks.Exists(b => String.Equals(b, requested, StringComparison.OrdinalIgnoreCase))) { chosenOption = option; break; }
                    }
                    decision = new CrossAreaResult
                    {
                        Source = chosenOption.Source,
                        Label = CrossAreaChoiceLabelPrefix + " (version " + chosenOption.VersionIndex.ToString() + " of " + chosenOption.VersionCount.ToString() + "): " + chosenOption.Source
                    };
                    if (versionOptions != null && !versionOptions.Exists(o => String.Equals(o.Texture, texture, StringComparison.Ordinal) && String.Equals(o.Palette, palette, StringComparison.Ordinal)))
                        versionOptions.AddRange(options);
                    if (versionSelection != null) versionSelection[texture] = chosenOption.Source;
                }
                else decision = CrossAreaBinding(texture, palette, candidates);
            }
            else decision = CrossAreaBinding(texture, palette, candidates);
        }
        if (!decision.Bound)
        {
            refusal = decision.Reason;
            refusals[key] = refusal;
            return null;
        }
        DqixTextureEvidence.Resource chosen = null;
        if (!resources.TryGetValue(decision.Source, out chosen))
        {
            refusal = "the chosen area bank did not read for " + texture;
            refusals[key] = refusal;
            return null;
        }
        // Expose only the proved texture and palette to BuildFrame. Appending the whole donor bank
        // would let its other textures or palettes bypass the proof for later materials.
        DqixTextureEvidence.Resource exposed = new DqixTextureEvidence.Resource();
        foreach (DqixTextureEvidence.Texture textureEntry in chosen.Textures)
            if (String.Equals(DqixTextureEvidence.DisplayName(textureEntry.NameBytes), texture, StringComparison.Ordinal)) { exposed.Textures.Add(textureEntry); break; }
        if (!String.IsNullOrEmpty(palette))
            foreach (DqixTextureEvidence.Palette paletteEntry in chosen.Palettes)
                if (String.Equals(DqixTextureEvidence.DisplayName(paletteEntry.NameBytes), palette, StringComparison.Ordinal)) { exposed.Palettes.Add(paletteEntry); break; }
        Donor donor = new Donor { Source = decision.Label, Data = exposed };
        bound[key] = donor;
        if (!donors.Contains(donor)) donors.Add(donor);
        if (evidence != null)
        {
            if (decision.Label.StartsWith(CrossAreaUniqueLabelPrefix, StringComparison.Ordinal))
            {
                CrossAreaProvedCarrier info = proved.Find(p => String.Equals(p.Carrier.Source, decision.Source, StringComparison.Ordinal));
                string shape = info == null ? "complete" : info.Texture.Width.ToString() + "x" + info.Texture.Height.ToString() + " format " + info.Texture.Format.ToString() + " decoded";
                evidence.AppendLine("Cross-area unique-copy fallback: " + texture + "/" + palette + " -> " + decision.Label +
                    "; unique exact name across " + index.Archives.ToString() + " .ambl archives (" + index.Banks.ToString() + " banks); material/layout reference matched; " + shape);
            }
            else if (decision.Label.StartsWith(CrossAreaChoiceLabelPrefix, StringComparison.Ordinal) && options != null)
            {
                StringBuilder all = new StringBuilder();
                foreach (TextureVersionOption option in options)
                {
                    if (all.Length > 0) all.Append("; ");
                    all.Append("version ").Append(option.VersionIndex.ToString()).Append("/").Append(option.VersionCount.ToString()).Append(" ")
                        .Append(option.Source).Append(" (" + option.BankCount.ToString() + " bank(s): ").Append(String.Join(",", option.Banks.ToArray())).Append(")");
                }
                evidence.AppendLine("Cross-area differing-copy selection: " + texture + "/" + palette + " -> " + decision.Label + "; real versions: " + all.ToString());
            }
            else evidence.AppendLine("Cross-area identical-copy fallback: " + texture + "/" + palette + " -> " + decision.Label);
        }
        return donor;
    }
    static string Name(byte[] b, int p)
    {
        Range(b, p, 16); int n = 0; while (n < 16 && b[p + n] != 0) n++;
        Need(b.Skip(p).Take(n).All(c => c >= 32 && c < 127), "Opaque scene material name is unsupported.");
        Need(b.Skip(p + n).Take(16 - n).All(c => c == 0), "Noncanonical raw scene name padding is unsupported.");
        return Encoding.ASCII.GetString(b, p, n);
    }
    static byte[] Read(string path, int max, CancellationToken token)
    {
        DqixViewerStartup.NoLinks(path);
        using (var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Need(input.Length > 0 && input.Length <= max, "Area source size limit.");
            byte[] b = new byte[(int)input.Length]; int p = 0;
            while (p < b.Length) { token.ThrowIfCancellationRequested(); int n = input.Read(b, p, Math.Min(65536, b.Length - p)); Need(n > 0, "Truncated area source."); p += n; }
            return b;
        }
    }
    // A prepared build keeps the unpacked ROM under <workspace>\<rom>\<build>\UNPACKED, while a flat
    // workspace may hold it at the root. Both layouts are checked, two levels deep, and a miss names
    // every folder that was tried, so the message says where the files are expected.
    public static string MapFolder(string workspace)
    {
        if (String.IsNullOrEmpty(workspace)) throw new ArgumentNullException("workspace");
        string root = System.IO.Path.GetFullPath(workspace);
        List<string> tried = new List<string>();
        string direct = System.IO.Path.Combine(root, "UNPACKED", "data", "data", "map");
        tried.Add(direct);
        if (System.IO.Directory.Exists(direct)) return DqixModelResources.LocalPath(root, @"UNPACKED\data\data\map");
        if (System.IO.Directory.Exists(root))
            foreach (string first in System.IO.Directory.GetDirectories(root))
            {
                string one = System.IO.Path.Combine(first, "UNPACKED", "data", "data", "map");
                tried.Add(one);
                if (System.IO.Directory.Exists(one)) return DqixModelResources.LocalPath(first, @"UNPACKED\data\data\map");
                foreach (string second in System.IO.Directory.GetDirectories(first))
                {
                    string two = System.IO.Path.Combine(second, "UNPACKED", "data", "data", "map");
                    tried.Add(two);
                    if (System.IO.Directory.Exists(two)) return DqixModelResources.LocalPath(second, @"UNPACKED\data\data\map");
                }
            }
        throw new System.IO.DirectoryNotFoundException("The map view cannot find the unpacked map tree. Looked in: "
            + String.Join("; ", tried.ToArray()) + ". Prepare the workspace, or choose the folder that holds its UNPACKED tree.");
    }
    public static List<string> Discover(string workspace)
    {
        string root = MapFolder(workspace);
        var paths = Directory.GetFiles(root, "*.amdj"); Need(paths.Length <= 2000, "Area discovery limit.");
        return paths.Select(System.IO.Path.GetFileNameWithoutExtension).Where(a => ResolveAmblPath(root, a, CancellationToken.None) != null)
            .OrderBy(p => p, StringComparer.Ordinal).ToList();
    }
    // O00/O01 keep two AMDJ scene variants beneath a single AMBL. Accept the
    // shared companion only when its actual BMBL 0x65 group names the requested
    // variant exactly; a similarly named archive is never enough.
    public static string ResolveAmblPath(string map, string area, CancellationToken token)
    {
        Need(!String.IsNullOrEmpty(area) && area.All(c => Char.IsLetterOrDigit(c) || c == '_'), "Unsafe area name.");
        string direct = DqixModelResources.LocalPath(map, area + ".ambl");
        if (File.Exists(direct)) return direct;
        if (area.Length != 4 || (area[3] != 'a' && area[3] != 'b')) return null;
        string shared = DqixModelResources.LocalPath(map, area.Substring(0, 3) + ".ambl");
        if (!File.Exists(shared)) return null;
        var archive = ReadArchive(shared, token);
        foreach (var member in archive.Members.Values)
        {
            if (!member.Name.EndsWith(".bmbl", StringComparison.Ordinal)) continue;
            foreach (var i in ReadScript(member.Data))
                if (i.Opcode == 0x65 && i.Args.Length >= 5 && i.Text(4) == area) return shared;
        }
        return null;
    }
    // Resolve a BMBL-declared bank name to a stored .nsbtx member. Exact match wins.
    // If no exact member exists, drop the leading zero run after the first letter
    // (F020M00T1 -> F20M00T1) only when exactly one stored bank matches. Zero or
    // more than one match leaves the bank unresolved and lets the caller report it.
    public static string NormalizeBankAliasName(string name)
    {
        if (String.IsNullOrEmpty(name) || name.Length < 2 || !Char.IsLetter(name[0])) return name;
        int i = 1;
        while (i < name.Length && name[i] == '0') i++;
        if (i <= 1 || i >= name.Length) return name;
        return name.Substring(0, 1) + name.Substring(i);
    }
    public static Member ResolveBankMember(Archive ambl, string name, out string storedName, out string aliasError)
    {
        storedName = name; aliasError = null;
        if (ambl == null || String.IsNullOrEmpty(name)) return null;
        Member exact;
        if (ambl.Members.TryGetValue(name + ".nsbtx", out exact)) return exact;
        string normalized = NormalizeBankAliasName(name);
        if (String.Equals(normalized, name, StringComparison.Ordinal)) return null;
        List<Member> matches = new List<Member>();
        foreach (var member in ambl.Members.Values)
        {
            if (!member.Name.EndsWith(".nsbtx", StringComparison.Ordinal)) continue;
            string stem = member.Name.Substring(0, member.Name.Length - 6);
            if (String.Equals(NormalizeBankAliasName(stem), normalized, StringComparison.Ordinal)) matches.Add(member);
        }
        if (matches.Count == 1)
        {
            storedName = matches[0].Name.Substring(0, matches[0].Name.Length - 6);
            return matches[0];
        }
        if (matches.Count > 1)
        {
            matches.Sort(delegate(Member left, Member right) { return StringComparer.Ordinal.Compare(left.Name, right.Name); });
            List<string> names = new List<string>();
            foreach (var match in matches) names.Add(match.Name.Substring(0, match.Name.Length - 6));
            aliasError = "Ambiguous BMBL shared texture bank alias: " + name + " matches " + String.Join(",", names.ToArray()) + ".";
        }
        return null;
    }
    // Read names from the actual NARC filename table, not inventory heuristics. Retail area
    // archives have a flat root; unfamiliar directory structures fail closed.
    public static Archive ReadArchive(string path, CancellationToken token)
    {
        byte[] b = Read(path, 32 * 1024 * 1024, token);
        var members = DqixAssetContainers.ReadNarc(b); Need(members.Count <= 4096, "Area member count limit.");
        int pos = U16(b, 12), names = -1, end = -1;
        for (int i = 0; i < U16(b, 14); i++)
        {
            int size = Offset(b, pos + 4); Range(b, pos, size);
            if (Encoding.ASCII.GetString(b, pos, 4) == "BTNF") { Need(names < 0, "Duplicate NARC names."); names = pos + 8; end = pos + size; }
            pos = checked(pos + size);
        }
        Need(names >= 0 && names <= end - 8 && U16(b, names + 6) == 1 && U16(b, names + 4) == 0, "Only a flat named area NARC is supported.");
        pos = checked(names + Offset(b, names)); Need(pos >= names + 8 && pos < end, "Area NARC name offset.");
        var result = new Archive { Path = path, SHA256 = DqixAssetContainers.Hash(b) }; long decoded = 0;
        foreach (var m in members)
        {
            token.ThrowIfCancellationRequested(); Need(pos < end, "Truncated area member name."); int size = b[pos++];
            Need(size > 0 && size < 128 && pos <= end - size, "Area subdirectories/empty names unsupported.");
            string name = Encoding.ASCII.GetString(b, pos, size); pos += size;
            Need(name.All(c => c >= 32 && c < 127) && name.IndexOfAny(new[] { '/', '\\', ':', '"' }) < 0 && name.IndexOf("..", StringComparison.Ordinal) < 0, "Unsafe area member name.");
            byte[] data = m.Data;
            if (data.Length >= 4 && data[0] == 16)
            {
                int length = data[1] | data[2] << 8 | data[3] << 16;
                Need(length > 0 && length <= 8 * 1024 * 1024, "Decoded area member limit.");
                data = DqixModelResources.Lz10(data, token);
            }
            decoded += data.Length; Need(decoded <= 64 * 1024 * 1024, "Decoded area archive limit.");
            Need(!result.Members.ContainsKey(name), "Duplicate area member name.");
            result.Members.Add(name, new Member { Name = name, Index = m.Index, Offset = m.Offset, StoredLength = m.Length,
                StoredHash = DqixAssetContainers.Hash(m.Data), NativeHash = DqixAssetContainers.Hash(data), Data = data });
        }
        Need(pos < end && b[pos] == 0, "Unexpected NARC filename count."); return result;
    }
    // Raw first. A count word of 0x10 or 0x11 looks exactly like an LZ10 or LZ11 stamp, so a file that
    // reads raw is never treated as compressed. Only a failed raw read tries the wrapper, and only when
    // its declared size is plausible. Both reasons are reported when both fail.
    public static List<Instruction> ReadScript(byte[] b)
    {
        string raw;
        try { return ScriptBody(b); }
        catch (InvalidDataException error) { raw = error.Message; }
        string lz = null;
        byte[] expanded = Expand(b, out lz);
        if (expanded != null)
        {
            try { return ScriptBody(expanded); }
            catch (InvalidDataException error) { lz = error.Message; }
        }
        throw new InvalidDataException("raw: " + raw + (lz == null ? "" : "; LZ: " + lz));
    }
    // A wrapper is tried only when its declared size is plausible: 32 bytes to 8 MiB, and not equal to
    // the stored length, which would mean no compression at all.
    static byte[] Expand(byte[] b, out string why)
    {
        why = null;
        if (b == null || b.Length < 8 || (b[0] != 0x10 && b[0] != 0x11)) return null;
        int size = b[1] | (b[2] << 8) | (b[3] << 16);
        if (size < 32 || size > 8 * 1024 * 1024 || size == b.Length) return null;
        try { return DqixLzDecompressor.Decompress(b); }
        catch (Exception error) { why = error.Message; return null; }
    }
    static List<Instruction> ScriptBody(byte[] b)
    {
        Range(b, 0, 16); int count = Offset(b, 0), start = Offset(b, 4), length = Offset(b, 8);
        // The bound comes from the file, not from a fixed limit: count * 4 is the smallest instruction,
        // and it must fit between offset 16 and the end of the file. The refusal names both numbers.
        Need(start >= 16, "Scene string pool starts at " + start + ", below 16.");
        Need(count <= (b.Length - 16) / 4, "Declared scene count " + count + " does not fit in " +
            b.Length + " bytes (largest fitting count " + ((b.Length - 16) / 4) + ").");
        Range(b, start, length);
        var result = new List<Instruction>(); int pos = 16;
        for (int j = 0; j < count; j++)
        {
            Range(b, pos, 4); Need(pos <= start - 4, "Scene instructions overlap strings."); int argc = b[pos + 2];
            Need(argc <= 128, "Scene argument limit."); int args = checked(pos + ((3 + (argc + 3) / 4 + 3) & ~3));
            Need(args <= start - argc * 4, "Scene arguments overlap strings."); var values = new object[argc];
            for (int i = 0; i < argc; i++)
            {
                int kind = b[pos + 3 + i / 4] >> (2 * (i % 4)) & 3, value = I32(b, args + i * 4);
                if (kind == 1) values[i] = value;
                else if (kind == 2) { double f = BitConverter.ToSingle(b, args + i * 4); Need(!Double.IsNaN(f) && !Double.IsInfinity(f), "Nonfinite scene argument."); values[i] = f; }
                else if (kind == 0)
                {
                    if (value == -1) values[i] = "";
                    else if (value < 0) values[i] = null;
                    else
                    {
                        Need(value < length, "Scene string offset."); int at = start + value, stop = at;
                        while (stop < start + length && b[stop] != 0) stop++;
                        Need(stop < start + length && stop - at <= 4096, "Unterminated/oversized scene string.");
                        values[i] = Encoding.GetEncoding(932).GetString(b, at, stop - at);
                    }
                }
                else throw new InvalidDataException("Unsupported scene parameter tag.");
            }
            result.Add(new Instruction { Opcode = U16(b, pos), Args = values }); pos = args + argc * 4;
        }
        return result;
    }
    struct Dict { public int Count, Data, Names; }
    static Dict Dictionary(byte[] b, int p, int stride)
    {
        Range(b, p, 12); int n = b[p + 1], at = checked(p + 12 + n * 4);
        Need(b[p] == 0 && U16(b, at) == stride, "Unsupported pattern dictionary."); at += 4;
        Range(b, at, checked((stride + 16) * n)); return new Dict { Count = n, Data = at, Names = at + stride * n };
    }
    public static List<Pattern> ReadPatterns(byte[] b)
    {
        Range(b, 0, 20); Need(Encoding.ASCII.GetString(b, 0, 4) == "BTP0" && Offset(b, 8) == b.Length && U16(b, 4) == 0xfeff && U16(b, 12) == 16, "Invalid NSBTP header.");
        int sections = U16(b, 14); Need(sections > 0 && sections <= 16, "NSBTP section limit."); var result = new List<Pattern>();
        for (int s = 0; s < sections; s++)
        {
            int block = Offset(b, 16 + s * 4); Range(b, block, 8);
            Need(Encoding.ASCII.GetString(b, block, 4) == "PAT0" && Offset(b, block + 4) == b.Length - block, "Unsupported PAT0 section.");
            var clips = Dictionary(b, block + 8, 4);
            for (int c = 0; c < clips.Count; c++)
            {
                int p = checked(block + Offset(b, clips.Data + c * 4)); Range(b, p, 12);
                var clip = new Pattern { Name = DisplayName(b, clips.Names + c * 16), Frames = U16(b, p + 4) };
                Need(clip.Frames > 0, "Empty NSBTP clip."); int nt = b[p + 6], np = b[p + 7], to = checked(p + U16(b, p + 8)), po = checked(p + U16(b, p + 10));
                Range(b, to, nt * 16); Range(b, po, np * 16); var tracks = Dictionary(b, p + 12, 8);
                for (int t = 0; t < tracks.Count; t++)
                {
                    int a = tracks.Data + t * 8, n = Offset(b, a), keys = checked(p + U16(b, a + 6));
                    Need(n > 0 && n <= 65536, "Pattern key count limit."); Range(b, keys, n * 4);
                    var track = new PatternTrack { Material = DisplayName(b, tracks.Names + t * 16) }; int previous = -1;
                    for (int k = 0; k < n; k++)
                    {
                        int f = U16(b, keys + k * 4), tx = b[keys + k * 4 + 2], pal = b[keys + k * 4 + 3];
                        Need(f >= previous && f < clip.Frames && tx < nt && pal < np, "Invalid pattern key/frame/name index."); previous = f;
                        track.Keys.Add(new PatternKey { Frame = f, Texture = DisplayName(b, to + tx * 16), Palette = DisplayName(b, po + pal * 16) });
                    }
                    clip.Tracks.Add(track);
                }
                result.Add(clip);
            }
        }
        return result;
    }

    public sealed class MaterialFrame
    {
        public string Path; public DqixModelTexture Texture; public List<System.Numerics.Vector2> UV;
        public DqixTextureEvidence.Texture NativeTexture;
        // The stored texture/palette names and which donor set supplied each one. The zone chain rule
        // makes the first donor that carries a name win; this records the provenance per frame.
        public string TextureName, PaletteName, TextureSource, PaletteSource;
    }
    public sealed class PartState
    {
        public DqixModelPart Part; public int Flags; public Pattern Pattern; public PatternTrack Track;
        public MaterialFrame Rest;
        public MaterialTrack UVTrack, ColorTrack;
        public List<System.Numerics.Vector2> SourceUV;
        public DqixModelResources.Addressing Address;
        public DqixModelMesh AnimatedMesh;
        public DqixModelPart SourcePart;
        public Matrix3D World;
        public PlacementInfo Placement;
        public string MissingTexture, MissingReason;
        public readonly Dictionary<string, MaterialFrame> Frames = new Dictionary<string, MaterialFrame>(StringComparer.Ordinal);
    }
    // Scene structure exposed for export: every BMBL group, every BMDJ placement and every declared
    // collision instance, so a scene format can keep the same names and parent hierarchy as the
    // preview. Positions are the decoded values; nothing is guessed.
    public sealed class GroupInfo
    {
        public string Name; public Vector3D Position; public int Index;
    }
    public sealed class PlacementInfo
    {
        public int Key, ResourceKey, ParentKey, Flags, GroupIndex, ScriptIndex;
        public string InstanceName, ResourceName, ModelName, Kind, Group;
        public Vector3D Position, Scale, Rotation;
        public bool RotationUnsupported, Collision, Package, HasMesh, Visible;
        public Matrix3D World = Matrix3D.Identity;
    }
    public sealed class CollisionInfo
    {
        public string Name, MemberName, Group;
        public int PlacementKey = -1, GroupIndex, ScriptIndex;
        public bool DirectPlacement, Unplaced;
        public Matrix3D World = Matrix3D.Identity;
    }
    public sealed class MissingComponent
    {
        public string Kind, Name, Detail, Model, Material, Texture;
        public int PlacementKey = -1;
        public bool HasWorld, Marker;
        public Point3D WorldPosition;
    }
    public sealed class Scene : IDisposable
    {
        public string Area, Directory, Evidence;
        public int ConversionCacheHits, ConversionCacheMisses;
        public double ConversionMilliseconds, GeometryDecodeMilliseconds, CacheIoAndValidationMilliseconds;
        public readonly SortedDictionary<string, string> ConversionOutputSHA256 = new SortedDictionary<string, string>(StringComparer.Ordinal);
        // The two archives the scene was decoded from, with their hashes, so an export can name its source.
        public string AmblPath, AmblSHA256, AmdjPath, AmdjSHA256;
        public int SourceFrames = 1, Resources, Instances, CollisionResources, MissingResources, OmittedPlacements;
        public Rect3D Bounds = Rect3D.Empty;
        public readonly List<PartState> States = new List<PartState>();
        public readonly List<GroupInfo> Groups = new List<GroupInfo>();
        public readonly List<PlacementInfo> Placements = new List<PlacementInfo>();
        public readonly List<CollisionInfo> Collisions = new List<CollisionInfo>();
        public readonly List<MissingComponent> Missing = new List<MissingComponent>();
        // Real differing-copy versions exposed by the map panel selector, and the representative
        // source chosen for each texture in this scene (default first version if no pick was given).
        public readonly List<TextureVersionOption> TextureVersionOptions = new List<TextureVersionOption>();
        public readonly Dictionary<string, string> TextureVersionSelection = new Dictionary<string, string>(StringComparer.Ordinal);
        public int PatternTracks { get { return States.Count(s => s.Track != null && s.Frames.Count > 0); } }
        public int UVTracks { get { return States.Count(s => s.UVTrack != null); } }
        public int ColorTracks { get { return States.Count(s => s.ColorTrack != null); } }
        public int SkeletalInstances { get { return States.Count(s => s.AnimatedMesh != null); } }
        public int UntexturedParts { get { return States.Count(s => s.Rest == null && !s.Part.HasFlatColor); } }
        // First native day phase that draws any model geometry, or -1 when every state is hidden in all four
        // phases. The preview and the export both use this so they never pick different phase-0 contents.
        public int FirstVisibleTimeOfDay()
        {
            for (int phase = 0; phase < 4; phase++)
                foreach (var state in States)
                    if ((state.Flags & 0x10) == 0 && (state.Flags & (1 << phase)) != 0 && state.Part != null && state.Part.Positions != null &&
                        state.Part.Positions.Count > 0 && state.Part.Indices != null && state.Part.Indices.Count >= 3) return phase;
            return -1;
        }
        // Bounds of every placed part of one placement in current part coordinates. Used by the Maps panel
        // to frame and box the selected object. Returns Rect3D.Empty when the placement has no model geometry
        // (collision placement, missing model, hidden or omitted).
        public Rect3D BoundsOfPlacement(PlacementInfo placement)
        {
            Rect3D bounds = Rect3D.Empty;
            if (placement == null) return bounds;
            foreach (var state in States)
                if (state.Placement == placement && state.Part != null && state.Part.Positions != null)
                    foreach (System.Numerics.Vector3 p in state.Part.Positions) bounds.Union(DqixModelWindowsGeometry.ToPoint3D(p));
            return bounds;
        }
        public List<DqixModelPart> Evaluate(int timeOfDay, int frame)
        { return EvaluateAt(timeOfDay, frame); }
        public List<DqixModelPart> EvaluateAt(int timeOfDay, long frame)
        {
            Need(timeOfDay >= 0 && timeOfDay < 4 && frame >= 0, "Scene time/frame out of range.");
            var parts = new List<DqixModelPart>();
            var posed = new HashSet<DqixModelMesh>();
            foreach (var state in States)
            {
                if ((state.Flags & 0x10) != 0 || (state.Flags & (1 << timeOfDay)) == 0) continue;
                var sample = state.Rest;
                if (state.Pattern != null)
                {
                    var key = state.Track.Sample((int)(frame % state.Pattern.Frames));
                    state.Frames.TryGetValue(key.Texture + "\0" + key.Palette, out sample);
                }
                state.Part.TexturePath = sample == null ? null : sample.Path;
                if (sample != null)
                {
                    if (state.UVTrack == null || !ApplyUV(state, sample, frame))
                        SetUvIfChanged(state.Part, sample.UV);
                }
                if (state.ColorTrack != null)
                {
                    int diffuse = state.ColorTrack.Value(0, frame), ambient = state.ColorTrack.Value(1, frame), specular = state.ColorTrack.Value(2, frame), emission = state.ColorTrack.Value(3, frame);
                    state.Part.MaterialR = Expand(diffuse & 31); state.Part.MaterialG = Expand((diffuse >> 5) & 31); state.Part.MaterialB = Expand((diffuse >> 10) & 31);
                    state.Part.AmbientR = Expand(ambient & 31); state.Part.AmbientG = Expand((ambient >> 5) & 31); state.Part.AmbientB = Expand((ambient >> 10) & 31);
                    state.Part.SpecularR = Expand(specular & 31); state.Part.SpecularG = Expand((specular >> 5) & 31); state.Part.SpecularB = Expand((specular >> 10) & 31);
                    state.Part.EmissionR = Expand(emission & 31); state.Part.EmissionG = Expand((emission >> 5) & 31); state.Part.EmissionB = Expand((emission >> 10) & 31);
                    state.Part.NativeAlpha = Math.Min(31, state.ColorTrack.Value(4, frame));
                }
                if (state.AnimatedMesh != null)
                {
                    var mesh = state.AnimatedMesh;
                    if (posed.Add(mesh)) DqixModelSkin.Pose(mesh, 0, (frame / 60.0) % Math.Max(1.0 / 60, mesh.Clips[0].Duration), true);
                    for (int i = 0; i < state.Part.Positions.Count; i++) state.Part.Positions[i] = DqixModelWindowsGeometry.ToVector3(state.World.Transform(DqixModelWindowsGeometry.ToPoint3D(state.SourcePart.Positions[i])));
                }
                parts.Add(state.Part);
            }
            return parts;
        }
        static int Expand(int n) { return (n << 3) | (n >> 2); }
        static void SetUvIfChanged(DqixModelPart part, List<System.Numerics.Vector2> uv)
        {
            if (part.UV.Count == uv.Count)
            {
                bool same = true;
                for (int i = 0; i < uv.Count; i++)
                    if (part.UV[i] != uv[i]) { same = false; break; }
                if (same) return;
            }
            part.UV = uv;
        }
        static bool ApplyUV(PartState state, MaterialFrame sample, long frame)
        {
            var t = state.UVTrack; var a = state.Address;
            // Callback type 3's nonrotated texture matrix, same fixed-point operations as
            // ResolveTextureTransform. Native rotation requires the full SDK matrix callback.
            int rot = t.Value(2, frame);
            // Rotating tracks are no longer dropped at load; handle rotation below.
             var mode = new DqixModelResources.Addressing { Width = a.Width, Height = a.Height, Parameters = (a.Parameters & 0x3fffffff) | 0x40000000, CallbackType = 3,
                 Flags = 1 | 4, ScaleX = t.Value(0, frame), ScaleY = t.Value(1, frame), TranslateX = t.Value(3, frame), TranslateY = t.Value(4, frame) };
             // Non-rotated (identity rotation): verified path.
             if (rot == 0x10000000)
             {
                 try { DqixModelResources.ResolveTextureTransform(mode, sample.NativeTexture); }
                 catch { return false; }
                 bool baked = (a.Flags & 1) != 0 && (a.Flags & 14) == 12;
                 var uv = state.SourceUV.Select(p => new System.Numerics.Vector2(
                     (float)(p.X / (baked && a.ScaleX != 0 ? a.ScaleX / 4096.0 : 1) * mode.UMultiplier + mode.UOffset),
                     (float)(p.Y / (baked && a.ScaleY != 0 ? a.ScaleY / 4096.0 : 1) * mode.VMultiplier + mode.VOffset))).ToList();
                 SetUvIfChanged(state.Part, uv);
                 return true;
             }
             // Rotated: compute base scale/translate transform (ignoring rotation), then apply a 2D rotation
             // around the texture centre. Approximation pending emulator verification of the SDK matrix callback.
             try { DqixModelResources.ResolveTextureTransform(mode, sample.NativeTexture); }
             catch { return false; }
             bool bakedR = (a.Flags & 1) != 0 && (a.Flags & 14) == 12;
             int sinRaw = rot & 0xFFFF; if (sinRaw >= 0x8000) sinRaw -= 0x10000;
             int cosRaw = (rot >> 16) & 0xFFFF; if (cosRaw >= 0x8000) cosRaw -= 0x10000;
             double sinV = sinRaw / 4096.0;
             double cosV = cosRaw / 4096.0;
             if (!(!double.IsNaN(sinV) && !double.IsInfinity(sinV)) || !(!double.IsNaN(cosV) && !double.IsInfinity(cosV))) return false;
             var rotated = new System.Collections.Generic.List<System.Numerics.Vector2>();
             bool bad = false;
             foreach (var p in state.SourceUV)
             {
                 double u = p.X / (bakedR && a.ScaleX != 0 ? a.ScaleX / 4096.0 : 1) * mode.UMultiplier + mode.UOffset;
                 double v = p.Y / (bakedR && a.ScaleY != 0 ? a.ScaleY / 4096.0 : 1) * mode.VMultiplier + mode.VOffset;
                 double x = u - 0.5; double y = v - 0.5;
                 double rx = x * cosV - y * sinV;
                 double ry = x * sinV + y * cosV;
                 double ru = rx + 0.5; double rv = ry + 0.5;
                 if (!(!double.IsNaN(ru) && !double.IsInfinity(ru)) || !(!double.IsNaN(rv) && !double.IsInfinity(rv))) { bad = true; break; }
                 rotated.Add(new System.Numerics.Vector2((float)ru, (float)rv));
             }
             if (bad || rotated.Count != state.SourceUV.Count) return false;
             SetUvIfChanged(state.Part, rotated);
             return true;
        }
        public DqixModelTexture Texture(DqixModelPart part)
        {
            PartState state = States.First(s => s.Part == part);
            if (state.Rest != null && state.Rest.Path == part.TexturePath) return state.Rest.Texture;
            return state.Frames.Values.Where(f => f != null && f.Path == part.TexturePath).Select(f => f.Texture).FirstOrDefault();
        }
        public void Dispose()
        {
            lock (this)
            {
            States.Clear();
            if (Directory != null && System.IO.Directory.Exists(Directory))
                try { DqixViewerStartup.NoLinks(Directory); System.IO.Directory.Delete(Directory, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
    }
    sealed class ResourceRecord { public int Key, Flags, Mask; public string Name; }
    sealed class Placement { public int Key, Resource, Parent, Flags; public Vector3D Position, Scale, Rotation; public string InstanceName = ""; }
    sealed class Bank { public string Name, Source; public int Index; public DqixTextureEvidence.Resource Data; }
    sealed class Donor { public string Source; public DqixTextureEvidence.Resource Data; }
    static string Stem(string value)
    {
        Need(!String.IsNullOrEmpty(value) && value.IndexOfAny(new[] { '/', '\\', ':', '"' }) < 0 && !value.Contains(".."), "Invalid scene resource name.");
        return System.IO.Path.GetFileNameWithoutExtension(value);
    }
    static double Fixed(double value) { return Math.Truncate(value * 4096) / 4096; }
    static Vector3D Vector(Instruction i, int n) { return new Vector3D(Fixed(i.Number(n)), Fixed(i.Number(n + 1)), Fixed(i.Number(n + 2))); }
    static void Native(byte[] b, string magic)
    {
        Range(b, 0, 16); Need(Encoding.ASCII.GetString(b, 0, 4) == magic && Offset(b, 8) == b.Length, "Invalid scene native " + magic + ".");
    }
    // The converter may sit beside the code files (a source build, or the PowerShell app), or in the
    // workspace Runtime tools folder that a one-file build writes it to, because a published single file
    // has nothing beside itself. Every place is tried; the hash check that follows is unchanged, so a
    // different binary is still refused. Without this the map view never drew in a one-file build: it
    // looked only beside the code files and found nothing.
    static string ResolveConverter(DqixModelOptions options, string codeRoot)
    {
        var tried = new List<string>();
        if (options != null && !String.IsNullOrEmpty(options.ConverterPath)) tried.Add(options.ConverterPath);
        foreach (string folder in new[] { codeRoot, options == null ? null : options.Workspace })
        {
            if (String.IsNullOrEmpty(folder)) continue;
            tried.Add(System.IO.Path.Combine(folder, @"apicula-latest-windows\apicula.exe"));
            tried.Add(System.IO.Path.Combine(folder, @"apicula.exe"));
            tried.Add(System.IO.Path.Combine(folder, @"Runtime\tools\apicula-latest-windows\apicula.exe"));
        }
        foreach (string candidate in tried) if (System.IO.File.Exists(candidate)) return candidate;
        throw new InvalidDataException("The map view cannot find its converter (apicula.exe). Looked in: " +
            String.Join(", ", tried.ToArray()));
    }
    public static Scene Load(DqixModelOptions options, string area, CancellationToken token, Action<string> progress)
    {
        return Load(options, area, token, progress, null);
    }
    public static Scene Load(DqixModelOptions options, string area, CancellationToken token, Action<string> progress, IDictionary<string, string> textureChoices)
    {
        if (options == null) throw new ArgumentNullException("options");
        Dictionary<string, string> choices = textureChoices == null ? null : new Dictionary<string, string>(textureChoices, StringComparer.OrdinalIgnoreCase);
        foreach (string helper in new[] { "DqixAreaScenes.cs", "DqixModelResources.cs", "DqixModelGeometry.cs", "DqixModelRaster.cs" })
            Need(options.HelperHashes.ContainsKey(helper), "Area helpers must be startup-bound: " + helper);
        Need(area == Stem(area) && area.All(c => Char.IsLetterOrDigit(c) || c == '_'), "Invalid area name.");
        string codeRoot = String.IsNullOrEmpty(options.CodeDirectory) ? options.Workspace : options.CodeDirectory;
        foreach (var h in options.HelperHashes) Need(DqixModelResources.Hash(DqixModelResources.HelperFile(options, codeRoot, h.Key), token).Equals(h.Value, StringComparison.OrdinalIgnoreCase), "Viewer helper changed; restart viewer.");
        string converter = ResolveConverter(options, codeRoot);
        string converterHash = DqixModelResources.Hash(converter, token);
        Need(converterHash == DqixModelResources.ConverterSHA256, "Unsupported scene converter: " + converter);
        string map = DqixAreaScenes.MapFolder(options.Workspace);
        string amblPath = ResolveAmblPath(map, area, token);
        Need(amblPath != null, "No BMBL companion for area.");
        var ambl = ReadArchive(amblPath, token);
        string layoutCode = ReadLayoutCode(ambl);
        var amdj = ReadArchive(DqixModelResources.LocalPath(map, area + ".amdj"), token);
        string cache = DqixModelResources.LocalPath(options.Workspace, options.CacheDirectory);
        string root = DqixModelResources.LocalPath(cache, "area-" + Guid.NewGuid().ToString("N")); System.IO.Directory.CreateDirectory(root);
        var scene = new Scene { Area = area, Directory = root, AmblPath = ambl.Path, AmblSHA256 = ambl.SHA256, AmdjPath = amdj.Path, AmdjSHA256 = amdj.SHA256 }; var evidence = new StringBuilder();
        try
        {
            evidence.AppendLine(Version + ": preview only; no texture admission or replacement/export.");
            foreach (var archive in new[] { ambl, amdj })
            {
                evidence.AppendLine(archive.Path + " SHA256 " + archive.SHA256);
                foreach (var m in archive.Members.Values) evidence.AppendLine("  " + m.Index + " @" + m.Offset + "+" + m.StoredLength + " " + m.Name + " stored=" + m.StoredHash + " decoded=" + m.NativeHash);
            }
            var groups = new List<Tuple<string, Vector3D>>(); var declaredBanks = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var m in ambl.Members.Values.Where(m => m.Name.EndsWith(".bmbl", StringComparison.Ordinal)))
                foreach (var i in ReadScript(m.Data))
                {
                    if (i.Opcode == 0x65)
                    {
                        Need(i.Args.Length >= 5, "BMBL scene group arguments.");
                        Vector3D groupPosition = Vector(i, 1);
                        groups.Add(Tuple.Create(i.Text(4), groupPosition));
                        scene.Groups.Add(new GroupInfo { Name = i.Text(4), Position = groupPosition, Index = scene.Groups.Count });
                    }
                    if (i.Opcode == 0x6c) foreach (var a in i.Args) if (a is string && ((string)a).Length > 0) declaredBanks.Add(Stem((string)a));
                }
            Need(groups.Count > 0 && groups.Count <= 256, "No supported BMBL scene groups.");
            // Verified zone-chain rule (docs/specs/model-texture-binding.md and DqixZoneBankIndex): the
            // AMBL loads every .nsbtx member it stores in archive index order and prepends each to the
            // zone chain, so the last loaded bank is the chain head. The BMDJ record mask is an
            // animation retarget selector and never chooses texels. Only this archive's own banks are
            // used; a declared bank the AMBL does not store blocks the area explicitly.
            var banks = new List<Bank>();
            foreach (var member in ambl.Members.Values.Where(m => m.Name.EndsWith(".nsbtx", StringComparison.Ordinal)).OrderBy(m => m.Index))
            {
                string bankName = System.IO.Path.GetFileNameWithoutExtension(member.Name);
                Native(member.Data, "BTX0");
                string bankPath = System.IO.Path.Combine(root, bankName + ".nsbtx"); File.WriteAllBytes(bankPath, member.Data);
                banks.Add(new Bank { Name = bankName, Source = "area chain " + bankName, Index = member.Index, Data = DqixTextureEvidence.ReadRawNamesForInspection(bankPath) });
            }
            foreach (string declared in declaredBanks)
            {
                string storedBankName; string bankAliasError;
                Member declaredMember = ResolveBankMember(ambl, declared, out storedBankName, out bankAliasError);
                if (bankAliasError != null) throw new InvalidDataException(bankAliasError);
                Need(declaredMember != null, "Missing BMBL shared texture bank: " + declared);
                if (!String.Equals(storedBankName, declared, StringComparison.Ordinal)) evidence.AppendLine("Bank alias: " + declared + " -> " + storedBankName + ".nsbtx");
            }
            var crossAreaArchives = new Dictionary<string, Archive>(StringComparer.OrdinalIgnoreCase);
            var crossAreaResources = new Dictionary<string, DqixTextureEvidence.Resource>(StringComparer.Ordinal);
            var crossAreaRefusals = new Dictionary<string, string>(StringComparer.Ordinal);
            var crossAreaBound = new Dictionary<string, Donor>(StringComparer.Ordinal);
            int groupIndex = 0, scriptIndex = 0, nextMaterial = 0; long pixelBudget = 0; int triangleBudget = 0;
            foreach (var group in groups)
            foreach (var member in amdj.Members.Values.Where(m => m.Name.EndsWith(".bmdj", StringComparison.Ordinal) && m.Name.Contains(group.Item1)))
            {
                int thisScript = scriptIndex++;
                token.ThrowIfCancellationRequested(); var instructions = ReadScript(member.Data);
                var records = new Dictionary<int, ResourceRecord>(); var placements = new Dictionary<int, Placement>(); var names = new List<string>();
                var missingModels = new Dictionary<int, string>(); var geometryFailures = new Dictionary<int, string>();
                foreach (var i in instructions)
                {
                    if (i.Opcode == 0x6c)
                    {
                        Need(i.Args.Length >= 2 && !records.ContainsKey(i.Int(0)), "Duplicate/invalid BMDJ resource.");
                        records.Add(i.Int(0), new ResourceRecord { Key = i.Int(0), Name = Stem(i.Text(1)), Flags = i.Args.Length >= 3 ? i.Int(2) & 63 : 0, Mask = i.Args.Length >= 4 ? i.Int(3) : 0 });
                    }
                    else if (i.Opcode == 0x6f)
                    {
                        Need(i.Args.Length == 7 || i.Args.Length == 10 || i.Args.Length == 13 || i.Args.Length == 14, "Unsupported BMDJ placement dialect.");
                        Need(!placements.ContainsKey(i.Int(0)), "Duplicate BMDJ placement key.");
                        placements.Add(i.Int(0), new Placement { Key = i.Int(0), Resource = i.Int(1), Position = Vector(i, 2), Parent = i.Int(5),
                            InstanceName = i.Args.Length > 6 && i.Args[6] is string ? (string)i.Args[6] : "",
                            Scale = i.Args.Length > 10 ? Vector(i, 7) : new Vector3D(1, 1, 1),
                            Rotation = i.Args.Length > 7 ? Vector(i, i.Args.Length > 10 ? 10 : 7) : new Vector3D(),
                            Flags = i.Args.Length > 13 ? (i.Int(13) & 255) ^ 0x30 : 15 });
                    }
                    else if (i.Opcode == 0x70) names.Add(Stem(i.Text(0)));
                    else if (i.Opcode == 0x72) throw new InvalidDataException("Resource alternatives require a newer scene loader.");
                    else Need(new[] { 0x6a, 0x6b, 0x6d, 0x6e, 0x71 }.Contains(i.Opcode), "Unknown BMDJ opcode: " + i.Opcode);
                }
                Need(records.Count <= 512 && placements.Count <= 2048 && names.Count <= 8, "Scene group bounds.");
                var meshes = new Dictionary<int, DqixModelMesh>();
                var states = new Dictionary<DqixModelPart, PartState>();
                foreach (var record in records.Values)
                {
                    token.ThrowIfCancellationRequested(); scene.Resources++;
                    if (record.Name.Length >= 4 && record.Name[3] == 'A') { scene.CollisionResources++; continue; }
                    Member model;
                    if (!amdj.Members.TryGetValue(record.Name + ".nsbmd", out model)) { scene.MissingResources++; missingModels[record.Key] = record.Name; evidence.AppendLine("Missing model: " + record.Name); continue; }
                    if (progress != null) progress("Area " + area + ": " + record.Name);
                    try
                    {
                    Native(model.Data, "BMD0"); string folder = System.IO.Path.Combine(root, "g" + groupIndex + "r" + record.Key); System.IO.Directory.CreateDirectory(folder);
                    string input = System.IO.Path.Combine(folder, "source.nsbmd"); File.WriteAllBytes(input, model.Data);
                    var extra = new List<string>(); Member skeletal;
                    if ((record.Flags & 1) != 0 && amdj.Members.TryGetValue(record.Name + ".nsbca", out skeletal))
                    { string path = System.IO.Path.Combine(folder, "source.nsbca"); File.WriteAllBytes(path, skeletal.Data); extra.Add(path); }
                    var animationInputs = new List<Tuple<string, byte[]>>();
                    foreach (Member animation in extra.Select(path => new Member { Name = Path.GetFileName(path), Data = File.ReadAllBytes(path) }))
                        animationInputs.Add(Tuple.Create(animation.Name, animation.Data));
                    string arguments = "convert <source.nsbmd>" + String.Concat(extra.Select(path => " <" + Path.GetFileName(path) + ">"))
                        + (extra.Count > 0 ? " --all-animations" : "") + " -o <converted-directory>";
                    string conversionKey = DqixMapConversionCache.BuildKey(model.Data, animationInputs, converterHash, "3d4e91e", arguments);
                    bool conversionCacheHit; string convertedSHA256; DqixModelMesh mesh; double converterMs = 0, geometryMs = 0;
                    var conversionClock = System.Diagnostics.Stopwatch.StartNew();
                    DqixMapConversionCache.GetOrConvert(options.Workspace, conversionKey,
                        System.IO.Path.Combine(folder, "converted"),
                        delegate(string output)
                        {
                            var phase = System.Diagnostics.Stopwatch.StartNew();
                            DqixModelResources.ConvertBounded(converter, input, extra, output, token, progress);
                            phase.Stop(); converterMs += phase.Elapsed.TotalMilliseconds;
                        },
                        delegate(string path)
                        {
                            var phase = System.Diagnostics.Stopwatch.StartNew();
                            DqixModelMesh decoded = DqixModelGeometry.Read(path, token);
                            phase.Stop(); geometryMs += phase.Elapsed.TotalMilliseconds; return decoded;
                        },
                        token, out conversionCacheHit, out convertedSHA256, out mesh);
                    conversionClock.Stop();
                    scene.ConversionMilliseconds += converterMs;
                    scene.GeometryDecodeMilliseconds += geometryMs;
                    scene.CacheIoAndValidationMilliseconds += Math.Max(0, conversionClock.Elapsed.TotalMilliseconds - converterMs - geometryMs);
                    if (conversionCacheHit) scene.ConversionCacheHits++; else scene.ConversionCacheMisses++;
                    scene.ConversionOutputSHA256[record.Name] = convertedSHA256;
                    meshes.Add(record.Key, mesh);
                    var pairs = DqixTextureEvidence.ReadStaticMaterialBindings(input);
                    var addresses = DqixModelResources.MaterialAddresses(model.Data, pairs);
                    var own = DqixTextureEvidence.ReadRawNamesForInspection(input);
                    // Verified zone-chain rule (docs/specs/model-texture-binding.md): the model's own
                    // TEX0 is the first donor, then the AMBL's stored .nsbtx members in reverse archive
                    // index order (last loaded bank is the chain head). First donor with the stored
                    // name wins. A name absent from this own chain may bind only through the proved
                    // cross-area identical-copy rule below; never by a single other bank or a name search.
                    var donors = new List<Donor>();
                    donors.Add(new Donor { Source = "model TEX0", Data = own });
                    for (int bi = banks.Count - 1; bi >= 0; bi--) donors.Add(new Donor { Source = banks[bi].Source, Data = banks[bi].Data });
                    var ownTextures = new HashSet<string>(StringComparer.Ordinal);
                    foreach (Donor ownDonor in donors)
                        foreach (DqixTextureEvidence.Texture ownTexture in ownDonor.Data.Textures)
                        {
                            string ownTextureName = DqixTextureEvidence.DisplayName(ownTexture.NameBytes);
                            if (ownTextureName.Length > 0) ownTextures.Add(ownTextureName);
                        }
                    List<Pattern> patterns = new List<Pattern>(); Member pattern;
                    if ((record.Flags & 8) != 0)
                    {
                        if (amdj.Members.TryGetValue(record.Name + ".nsbtp", out pattern)) patterns = ReadPatterns(pattern.Data);
                        else
                        {
                            evidence.AppendLine(record.Name + ": declared texture-pattern animation is missing.");
                            scene.Missing.Add(new MissingComponent { Kind = "missing-pattern", Name = record.Name, Detail = "The BMDJ record declares texture-pattern animation, but the area archive stores no " + record.Name + ".nsbtp member; the rest frame is used.", Model = record.Name, Marker = false });
                        }
                    }
                    var uvTracks = new List<MaterialTrack>(); var colorTracks = new List<MaterialTrack>();
                    foreach (var kind in new[] { Tuple.Create(4, ".nsbta"), Tuple.Create(2, ".nsbma") })
                    {
                        Member animation;
                        if (!amdj.Members.TryGetValue(record.Name + kind.Item2, out animation)) continue;
                        try
                        {
                            var tracks = ReadMaterialTracks(animation.Data, kind.Item1 == 4);
                            if (kind.Item1 == 4) uvTracks.AddRange(tracks); else colorTracks.AddRange(tracks);
                        }
                        catch (InvalidDataException error) { evidence.AppendLine(record.Name + kind.Item2 + ": animation unavailable: " + error.Message); }
                    }
                    foreach (var part in mesh.Parts)
                    {
                        part.ModelName = mesh.ModelName; part.ModelIndex = 0;
                        var address = addresses.SingleOrDefault(a => a.Material == part.MaterialIndex && a.ConverterModelName == part.ModelName && a.ConverterMaterialName == part.MaterialName);
                        Need(address != null, "Native scene material identity mismatch.");
                        part.NativeAlpha = (int)(address.PolygonAttr >> 16 & 31); part.HasAlpha = part.NativeAlpha < 31;
                        part.DoubleSided = (address.PolygonAttr & (1u << 6)) != 0;
                        if (address.FlatColor) { part.HasFlatColor = true; part.FlatR = address.FlatR; part.FlatG = address.FlatG; part.FlatB = address.FlatB; }
                        part.ApplyMaterial = true;
                        var state = new PartState { Part = part, Address = address, SourceUV = part.UV.ToList() }; states.Add(part, state);
                        state.UVTrack = uvTracks.SingleOrDefault(t => t.Material == address.MaterialName);
                        state.ColorTrack = colorTracks.SingleOrDefault(t => t.Material == address.MaterialName);
                        if (state.UVTrack != null && state.UVTrack.Channels[2].Any(r => r != 0x10000000))
                        { evidence.AppendLine(record.Name + "/" + part.MaterialName + ": rotating UV callback present; not evaluated (track retained, non-rotating frames still apply)."); }
                        if (state.UVTrack != null) scene.SourceFrames = Math.Max(scene.SourceFrames, state.UVTrack.Frames);
                        if (state.ColorTrack != null) { part.HasAlpha |= state.ColorTrack.Channels[4].Any(a => a < 31); scene.SourceFrames = Math.Max(scene.SourceFrames, state.ColorTrack.Frames); }
                        var matching = patterns.SelectMany(p => p.Tracks.Where(t => t.Material == address.MaterialName).Select(t => Tuple.Create(p, t))).ToArray();
                        Need(matching.Length <= 1, "Ambiguous scene pattern material track.");
                        if (matching.Length == 1) { state.Pattern = matching[0].Item1; state.Track = matching[0].Item2; scene.SourceFrames = Math.Max(scene.SourceFrames, state.Pattern.Frames); }
                        var pair = pairs.Single(p => p.BlockOffset == address.Block && p.ModelIndex == address.ModelInBlock && p.MaterialIndex == address.Material);
                        state.MissingTexture = pair.TextureNameBytes == null ? "" : DqixTextureEvidence.DisplayName(pair.TextureNameBytes);
                        var uv = part.UV.ToList();
                        string crossAreaRefusal = null;
                        try
                        {
                            Need(String.IsNullOrEmpty(address.UnsupportedReason), address.UnsupportedReason);
                            if (!address.FlatColor)
                            {
                                // A material with no palette-list entry is valid only for a direct-colour (format 7)
                                // texture; BuildFrame enforces that exact format check and names the refusal otherwise.
                                Need(String.IsNullOrEmpty(pair.Reason) || pair.Reason == "material-has-no-palette-list-reference", "Unresolved scene texture/palette pairing: " + pair.Reason);
                                // A missing palette-list reference is an empty palette name, not a display name:
                                // DisplayName requires the exact 16-byte raw field and must not be called on null.
                                string restTexture = DqixTextureEvidence.DisplayName(pair.TextureNameBytes);
                                string restPalette = pair.PaletteNameBytes == null ? "" : DqixTextureEvidence.DisplayName(pair.PaletteNameBytes);
                                string restRefusal;
                                TryCrossAreaDonor(map, restTexture, restPalette, part.MaterialName, layoutCode, choices, scene.TextureVersionOptions, scene.TextureVersionSelection, root, ownTextures, donors, crossAreaArchives, crossAreaResources, crossAreaRefusals, crossAreaBound, evidence, token, out restRefusal);
                                if (!String.IsNullOrEmpty(restRefusal)) crossAreaRefusal = restRefusal;
                                state.Rest = BuildFrame(part, uv, address, donors, restTexture, restPalette, folder, "rest-" + part.MaterialIndex, ref pixelBudget, token);
                            }
                            if (state.Track != null)
                                foreach (var key in state.Track.Keys)
                                {
                                    string id = key.Texture + "\0" + key.Palette; if (state.Frames.ContainsKey(id)) continue;
                                    string keyRefusal;
                                    TryCrossAreaDonor(map, key.Texture, key.Palette, part.MaterialName, layoutCode, choices, scene.TextureVersionOptions, scene.TextureVersionSelection, root, ownTextures, donors, crossAreaArchives, crossAreaResources, crossAreaRefusals, crossAreaBound, evidence, token, out keyRefusal);
                                    if (!String.IsNullOrEmpty(keyRefusal)) crossAreaRefusal = keyRefusal;
                                    state.Frames.Add(id, BuildFrame(part, uv, address, donors, key.Texture, key.Palette, folder, "pattern-" + part.MaterialIndex + "-" + state.Frames.Count, ref pixelBudget, token));
                                }
                        }
                        catch (InvalidDataException error)
                        {
                            string failure = error.Message;
                            if (!String.IsNullOrEmpty(crossAreaRefusal) && failure.IndexOf("Cross-area identical-copy rule", StringComparison.Ordinal) < 0)
                                failure += " Cross-area identical-copy rule: " + crossAreaRefusal + ".";
                            state.Rest = null; state.Frames.Clear(); state.MissingReason = failure; evidence.AppendLine(record.Name + "/" + part.MaterialName + " untextured: " + failure);
                        }
                        part.UV = uv;
                    }
                    if ((record.Flags & 16) != 0)
                    {
                        evidence.AppendLine(record.Name + ": BCFG package/event state is not evaluated.");
                        scene.Missing.Add(new MissingComponent { Kind = "package-state", Name = record.Name, Detail = "BCFG package/event state is not evaluated; the declared package resource is listed with its placement, but its event-driven contents and state are not part of this static scene.", Model = record.Name, Marker = false });
                    }
                    if (mesh.Clips.Count > 1) evidence.AppendLine(record.Name + ": inspection uses first explicitly bound skeletal clip; event-driven clip selection is not evaluated.");
                    }
                    catch (InvalidDataException error)
                    {
                        meshes.Remove(record.Key); scene.MissingResources++; geometryFailures[record.Key] = error.Message;
                        evidence.AppendLine(record.Name + ": geometry unavailable: " + error.Message);
                    }
                }
                var placementInfos = new Dictionary<int, PlacementInfo>();
                foreach (var placement in placements.Values)
                {
                    ResourceRecord placementRecord;
                    records.TryGetValue(placement.Resource, out placementRecord);
                    string resourceName = placementRecord == null ? "" : placementRecord.Name;
                    bool collisionRecord = resourceName.Length >= 4 && resourceName[3] == 'A';
                    bool packageRecord = placementRecord != null && (placementRecord.Flags & 0x10) != 0;
                    var info = new PlacementInfo
                    {
                        Key = placement.Key, ResourceKey = placement.Resource, ParentKey = placement.Parent, Flags = placement.Flags,
                        InstanceName = placement.InstanceName ?? "", ResourceName = resourceName, Group = group.Item1, GroupIndex = groupIndex,
                        ScriptIndex = thisScript,
                        Position = placement.Position, Scale = placement.Scale, Rotation = placement.Rotation,
                        Collision = collisionRecord, Package = packageRecord,
                        Kind = collisionRecord ? "collision" : packageRecord ? "package" : "model"
                    };
                    placementInfos[placement.Key] = info;
                    scene.Placements.Add(info);
                    var seen = new HashSet<int>(); var chain = placement; var matrix = Matrix3D.Identity; int visibility = placement.Flags;
                    while (true)
                    {
                        Need(seen.Add(chain.Key) && seen.Count <= 64, "Cyclic/oversized scene hierarchy.");
                        // Nonzero native rotations await render-matrix convention proof. Never silently
                        // rotate incorrectly; this resource remains explicitly unavailable in this milestone.
                        if (chain.Rotation.LengthSquared > 0) break;
                        matrix.Scale(chain.Scale); matrix.Translate(chain.Position);
                        if (chain.Parent < 0) { matrix.Translate(group.Item2); break; }
                        Need(placements.TryGetValue(chain.Parent, out chain), "Missing scene parent key.");
                    }
                    bool rotated = chain.Rotation.LengthSquared > 0;
                    info.Visible = !((visibility & 0x10) != 0 || (visibility & 1) == 0);
                    if (rotated)
                    {
                        // Marker position uses declared translations only; the unproven rotation is not applied.
                        double mx = group.Item2.X, my = group.Item2.Y, mz = group.Item2.Z;
                        Placement walk = placement; var seenMarker = new HashSet<int>();
                        while (walk != null && seenMarker.Add(walk.Key))
                        {
                            mx += walk.Position.X; my += walk.Position.Y; mz += walk.Position.Z;
                            if (walk.Parent < 0) break;
                            Placement parentPlacement; if (!placements.TryGetValue(walk.Parent, out parentPlacement)) break;
                            walk = parentPlacement;
                        }
                        info.RotationUnsupported = true;
                        info.World = matrix;
                        scene.OmittedPlacements++;
                        evidence.AppendLine("Placement " + placement.Key + ": nonzero rotation unsupported.");
                        scene.Missing.Add(new MissingComponent { Kind = "unsupported-rotation", Name = String.IsNullOrEmpty(resourceName) ? ("placement_" + placement.Key) : resourceName,
                            Detail = "Placement " + placement.Key + " has a nonzero rotation; the rotation convention is not proven, so the placement is not drawn. Marker uses declared translations only.",
                            Model = resourceName, PlacementKey = placement.Key, HasWorld = true, WorldPosition = new Point3D(mx, my, mz), Marker = true });
                        continue;
                    }
                    info.World = matrix;
                    if (collisionRecord) continue;
                    if (missingModels.ContainsKey(placement.Resource))
                    {
                        info.ModelName = resourceName;
                        scene.Missing.Add(new MissingComponent { Kind = "missing-model", Name = resourceName, Detail = "The BMDJ record declares model " + resourceName + ", but the area archive stores no " + resourceName + ".nsbmd member.", Model = resourceName, PlacementKey = placement.Key, HasWorld = true, WorldPosition = matrix.Transform(new Point3D(0, 0, 0)), Marker = true });
                        continue;
                    }
                    if (geometryFailures.ContainsKey(placement.Resource))
                    {
                        info.ModelName = resourceName;
                        scene.Missing.Add(new MissingComponent { Kind = "missing-geometry", Name = resourceName, Detail = "Model " + resourceName + " could not be converted or read: " + geometryFailures[placement.Resource], Model = resourceName, PlacementKey = placement.Key, HasWorld = true, WorldPosition = matrix.Transform(new Point3D(0, 0, 0)), Marker = true });
                        continue;
                    }
                    DqixModelMesh mesh;
                    info.HasMesh = meshes.TryGetValue(placement.Resource, out mesh);
                    if (!info.HasMesh) continue;
                    info.ModelName = mesh.ModelName;
                    scene.Instances++;
                    foreach (var source in mesh.Parts)
                    {
                        triangleBudget += source.Indices.Count / 3; Need(triangleBudget <= 250000 && scene.States.Count < 8192, "Assembled scene geometry limit.");
                        var part = new DqixModelPart { MaterialIndex = nextMaterial++, MaterialName = source.MaterialName, ModelName = source.ModelName,
                            Positions = source.Positions.Select(p => DqixModelWindowsGeometry.ToVector3(matrix.Transform(DqixModelWindowsGeometry.ToPoint3D(p)))).ToList(), UV = source.UV.ToList(), Indices = source.Indices,
                            HasFlatColor = source.HasFlatColor, FlatR = source.FlatR, FlatG = source.FlatG, FlatB = source.FlatB, HasAlpha = source.HasAlpha,
                            ApplyMaterial = true, NativeAlpha = source.NativeAlpha, DoubleSided = source.DoubleSided,
                            TextureRepeatS = source.TextureRepeatS, TextureRepeatT = source.TextureRepeatT,
                            TextureMirrorS = source.TextureMirrorS, TextureMirrorT = source.TextureMirrorT };
                        foreach (var p in part.Positions) scene.Bounds.Union(DqixModelWindowsGeometry.ToPoint3D(p));
                        var template = states[source]; var instance = new PartState { Part = part, Flags = visibility, Rest = template.Rest, Pattern = template.Pattern, Track = template.Track,
                            UVTrack = template.UVTrack, ColorTrack = template.ColorTrack, SourceUV = template.SourceUV, Address = template.Address,
                            AnimatedMesh = mesh.Clips.Count > 0 && DqixModelSkin.Supported(mesh) ? mesh : null, SourcePart = source, World = matrix,
                            Placement = info, MissingTexture = template.MissingTexture, MissingReason = template.MissingReason };
                        if (instance.AnimatedMesh != null) scene.SourceFrames = Math.Max(scene.SourceFrames, (int)Math.Ceiling(mesh.Clips[0].Duration * 60));
                        foreach (var f in template.Frames) instance.Frames.Add(f.Key, f.Value); scene.States.Add(instance);
                        if (instance.Rest == null && !part.HasFlatColor)
                            scene.Missing.Add(new MissingComponent { Kind = "missing-texture", Name = String.IsNullOrEmpty(template.MissingTexture) ? (source.ModelName + "/" + source.MaterialName) : template.MissingTexture,
                                Detail = "Model " + source.ModelName + " material " + source.MaterialName + " has no verified texture: " + (template.MissingReason ?? "no verified source-specific texture binding."),
                                Model = source.ModelName, Material = source.MaterialName, Texture = template.MissingTexture, PlacementKey = placement.Key, HasWorld = true, WorldPosition = matrix.Transform(new Point3D(0, 0, 0)), Marker = false });
                    }
                }
                // Collision placement rule (docs/specs/map-extent.md): the .col2 mesh is local model
                // space. Its instance is the 0x6F placement whose resource is the collision record, or
                // the placement whose instance name equals the collision stem with index 3 changed
                // from A to M. Unplaced collision stays explicit at the origin; no position is guessed.
                foreach (var record in records.Values)
                {
                    if (record.Name.Length < 4 || record.Name[3] != 'A') continue;
                    string memberName = record.Name + ".col2";
                    var targets = new List<Placement>();
                    foreach (var p in placements.Values) if (p.Resource == record.Key) targets.Add(p);
                    bool direct = targets.Count > 0;
                    if (!direct)
                    {
                        string modelStem = record.Name.Substring(0, 3) + "M" + record.Name.Substring(4);
                        foreach (var p in placements.Values)
                            if (!String.IsNullOrEmpty(p.InstanceName) && String.Equals(p.InstanceName, modelStem, StringComparison.OrdinalIgnoreCase)) targets.Add(p);
                        if (targets.Count == 0)
                            foreach (var p in placements.Values)
                            {
                                ResourceRecord targetRecord;
                                if (records.TryGetValue(p.Resource, out targetRecord) && String.Equals(targetRecord.Name, modelStem, StringComparison.OrdinalIgnoreCase)) targets.Add(p);
                            }
                    }
                    if (!amdj.Members.ContainsKey(memberName))
                    {
                        scene.MissingResources++;
                        evidence.AppendLine("Missing collision: " + memberName);
                        bool hasTarget = targets.Count > 0 && placementInfos.ContainsKey(targets[0].Key) && !placementInfos[targets[0].Key].RotationUnsupported;
                        scene.Missing.Add(new MissingComponent { Kind = "missing-collision", Name = record.Name, Detail = "The BMDJ record declares collision resource " + record.Name + ", but the area archive stores no " + memberName + " member.", Model = record.Name, Material = memberName, PlacementKey = targets.Count > 0 ? targets[0].Key : -1, HasWorld = hasTarget, WorldPosition = hasTarget ? placementInfos[targets[0].Key].World.Transform(new Point3D(0, 0, 0)) : new Point3D(), Marker = true });
                        continue;
                    }
                    if (targets.Count == 0)
                    {
                        scene.Collisions.Add(new CollisionInfo { Name = record.Name, MemberName = memberName, Group = group.Item1, GroupIndex = groupIndex, ScriptIndex = thisScript, Unplaced = true });
                        scene.Missing.Add(new MissingComponent { Kind = "collision-unplaced", Name = record.Name, Detail = "Collision member " + memberName + " has no 0x6F instance (by resource key or " + record.Name.Substring(0, 3) + "M-name rule); no position is guessed, so it is written unplaced at the origin.", Model = record.Name, Material = memberName, Marker = true });
                        continue;
                    }
                    foreach (var target in targets)
                    {
                        PlacementInfo pInfo;
                        if (!placementInfos.TryGetValue(target.Key, out pInfo)) continue;
                        if (pInfo.RotationUnsupported) continue;
                        scene.Collisions.Add(new CollisionInfo { Name = record.Name, MemberName = memberName, Group = group.Item1, GroupIndex = groupIndex, ScriptIndex = thisScript, PlacementKey = target.Key, DirectPlacement = direct, World = pInfo.World });
                    }
                }
                groupIndex++;
            }
            Need(scene.States.Count > 0 && !scene.Bounds.IsEmpty, "No supported visible model geometry in this area.");
            foreach (var a in new[] { ambl, amdj }) Need(DqixModelResources.Hash(a.Path, token) == a.SHA256, "Area archive changed while loading.");
            evidence.AppendLine("Approximation: native pattern, type-3 UV (non-rotated verified; rotating applied as an approximate 2D rotation around texture centre), material diffuse/emission/alpha and first explicitly bound skeletal clip. Exact DS lighting (ambient/specular), BCFG/event state, nonzero placement rotations and certified wall-clock timing are not evaluated. Tracks loop independently; playback uses adjustable inspection timing, not certified game timing.");
            scene.Evidence = evidence.ToString(); File.WriteAllText(System.IO.Path.Combine(root, "scene-evidence.txt"), scene.Evidence); return scene;
        }
        catch { scene.Dispose(); throw; }
    }
    // A scene material with no palette-list entry is valid only when the donor texture is a DS direct-colour
    // (format 7) texture, whose texels hold the colour. Same rule as the model viewer's DirectColourTexture;
    // no palette is invented for any other format.
    public static bool DirectColourSceneTexture(string paletteName, int textureFormat)
    {
        return String.IsNullOrEmpty(paletteName) && textureFormat == 7;
    }
    static MaterialFrame BuildFrame(DqixModelPart part, List<System.Numerics.Vector2> uv, DqixModelResources.Addressing address,
        List<Donor> donors, string texture, string palette, string folder, string filename, ref long budget, CancellationToken token)
    {
        var ts = donors.SelectMany(d => d.Data.Textures.Where(t => DqixTextureEvidence.DisplayName(t.NameBytes) == texture).Select(t => Tuple.Create(d, t))).ToArray();
        Need(ts.Length >= 1, "Missing/ambiguous scene-scoped texture or palette: texture " + texture + " is not in the model TEX0 or any area texture bank (" + donors.Count + " donor(s) searched).");
        DqixTextureEvidence.Palette donorPalette = null; string paletteSource;
        if (String.IsNullOrEmpty(palette))
        {
            Need(DirectColourSceneTexture(palette, ts[0].Item2.Format), "Missing/ambiguous scene-scoped texture or palette: material names no palette and texture " + texture + " is format " + ts[0].Item2.Format + ", not direct colour (format 7).");
            paletteSource = "direct colour (format 7)";
        }
        else
        {
            var ps = donors.SelectMany(d => d.Data.Palettes.Where(p => DqixTextureEvidence.DisplayName(p.NameBytes) == palette).Select(p => Tuple.Create(d, p))).ToArray();
            Need(ps.Length >= 1, "Missing/ambiguous scene-scoped texture or palette: palette " + palette + " for texture " + texture + " is not in the model TEX0 or any area texture bank (" + donors.Count + " donor(s) searched).");
            donorPalette = ps[0].Item2; paletteSource = ps[0].Item1.Source;
        }
        part.UV = uv.ToList();
        using (var pixels = DqixTextureEvidence.Decode(ts[0].Item2, donorPalette))
        {
            DqixModelResources.ResolveTextureTransform(address, ts[0].Item2);
                Need(part.HasTextureCoordinates, "Scene geometry has no texture coordinates.");
                part.UV = uv.Select(p => new System.Numerics.Vector2((float)(p.X * address.UMultiplier + address.UOffset), (float)(p.Y * address.VMultiplier + address.VOffset))).ToList();
                Need(part.UV.All(p => !Double.IsNaN(p.X) && !Double.IsInfinity(p.X) && !Double.IsNaN(p.Y) && !Double.IsInfinity(p.Y) && Math.Abs(p.X) <= 65536 && Math.Abs(p.Y) <= 65536), "Scene UV limit.");
                // The software sampler reads these flags from MaterialFrame.Texture. The GPU bridge
                // builds RenderTexture from the part's flags, so carry the same verified native
                // addressing onto the part or out-of-range map UVs clamp in the GPU preview.
                part.TextureRepeatS = address.RepeatS; part.TextureRepeatT = address.RepeatT;
                part.TextureMirrorS = address.MirrorS; part.TextureMirrorT = address.MirrorT;
                budget += (long)pixels.Width * pixels.Height; Need(budget <= 16777216, "Scene texture memory limit.");
                string path = System.IO.Path.Combine(folder, filename + ".png"); pixels.Save(path, ImageFormat.Png);
                var rasterTexture = DqixModelWindowsGeometry.LoadTexture(path);
                rasterTexture.RepeatS = address.RepeatS; rasterTexture.RepeatT = address.RepeatT;
                rasterTexture.MirrorS = address.MirrorS; rasterTexture.MirrorT = address.MirrorT;
                for (int i = 3; i < rasterTexture.Pixels.Length; i += 4) if (rasterTexture.Pixels[i] < 255) { part.HasAlpha = true; break; }
                return new MaterialFrame { Path = path, Texture = rasterTexture, UV = part.UV.ToList(), NativeTexture = ts[0].Item2,
                    TextureName = texture, PaletteName = palette, TextureSource = ts[0].Item1.Source, PaletteSource = paletteSource };
        }
    }
}

public sealed class DqixAreaCamera
{
    public Point3D Eye, Focus;
    public double Yaw = .5, Pitch = .15, Radius = 1;
    public Vector3D Forward { get { return new Vector3D(-Math.Sin(Yaw) * Math.Cos(Pitch), -Math.Sin(Pitch), -Math.Cos(Yaw) * Math.Cos(Pitch)); } }
    public void Fit(Rect3D bounds, double aspect)
    {
        Focus = new Point3D(bounds.X + bounds.SizeX / 2, bounds.Y + bounds.SizeY / 2, bounds.Z + bounds.SizeZ / 2);
        Radius = Math.Max(.01, new Vector3D(bounds.SizeX, bounds.SizeY, bounds.SizeZ).Length / 2); Yaw = .5; Pitch = .15;
        var c = new DqixModelCamera { Center = DqixModelWindowsGeometry.ToVector3(Focus), Radius = Radius, Yaw = Yaw, Pitch = Pitch }; c.Fit(aspect); Eye = DqixModelWindowsGeometry.ToPoint3D(c.Position);
    }
    public void Look(double dx, double dy) { Yaw -= dx; Pitch = Math.Max(-1.4, Math.Min(1.4, Pitch + dy)); }
    public void Orbit(double dx, double dy)
    {
        double distance = Math.Max(.01, (Eye - Focus).Length); Yaw += dx; Pitch = Math.Max(-1.4, Math.Min(1.4, Pitch + dy)); Eye = Focus - Forward * distance;
    }
    public void Move(double forward, double right, double up, double seconds, double speed)
    {
        var side = Vector3D.CrossProduct(Forward, new Vector3D(0, 1, 0)); side.Normalize();
        var direction = Forward * forward + side * right + new Vector3D(0, up, 0);
        if (direction.LengthSquared == 0) return; direction.Normalize(); var delta = direction * seconds * speed;
        Eye += delta; Focus += delta;
    }
    public DqixModelCamera Snapshot()
    {
        return new DqixModelCamera { Center = DqixModelWindowsGeometry.ToVector3(Eye + Forward), Distance = 1, Radius = Radius, Yaw = Yaw, Pitch = Pitch, NearFactor = .0001 };
    }
}

// Separate inspection window keeps the admitted-texture selection/export contracts untouched.
public static class DqixMapConversionCache
{
    public const int SchemaVersion = 2;
    public const long BudgetBytes = 128L * 1024 * 1024;
    public const int EntryLimit = 128;
    const int MaxEntryBytes = 16 * 1024 * 1024;
    const string CacheFolder = "VIEWER_USER_DATA/map-conversion-cache-v2";

    static string Sha256(byte[] bytes)
    {
        using (SHA256 sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
    }
    static string Sha256Text(string text) { return Sha256(Encoding.UTF8.GetBytes(text)); }

    public static string BuildKey(byte[] modelBytes, IList<Tuple<string, byte[]>> animationInputs,
        string converterSHA256, string converterVersion, string converterArguments, int schemaVersion = SchemaVersion)
    {
        if (modelBytes == null) throw new ArgumentNullException("modelBytes");
        if (animationInputs == null) throw new ArgumentNullException("animationInputs");
        if (String.IsNullOrWhiteSpace(converterSHA256) || String.IsNullOrWhiteSpace(converterVersion) || String.IsNullOrWhiteSpace(converterArguments))
            throw new ArgumentException("Converter hash, version and arguments are required.");
        if (schemaVersion <= 0) throw new ArgumentOutOfRangeException("schemaVersion");
        var identity = new StringBuilder("dqix-map-conversion\n")
            .Append("schema=").Append(schemaVersion).Append('\n')
            .Append("converter-sha256=").Append(converterSHA256.ToLowerInvariant()).Append('\n')
            .Append("converter-version=").Append(converterVersion).Append('\n')
            .Append("arguments=").Append(converterArguments).Append('\n')
            .Append("model-length=").Append(modelBytes.LongLength).Append('\n')
            .Append("model-sha256=").Append(Sha256(modelBytes)).Append('\n');
        for (int i = 0; i < animationInputs.Count; i++)
        {
            var animation = animationInputs[i];
            if (animation == null || animation.Item1 == null || animation.Item2 == null) throw new ArgumentException("Animation cache input is incomplete.");
            identity.Append("animation-").Append(i).Append("-name=").Append(animation.Item1).Append('\n')
                .Append("animation-").Append(i).Append("-length=").Append(animation.Item2.LongLength).Append('\n')
                .Append("animation-").Append(i).Append("-sha256=").Append(Sha256(animation.Item2)).Append('\n');
        }
        return Sha256Text(identity.ToString());
    }

    static string Root(string workspace)
    {
        if (String.IsNullOrWhiteSpace(workspace)) throw new ArgumentException("Workspace root is required.");
        string fullWorkspace = Path.GetFullPath(workspace).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string root = Path.GetFullPath(Path.Combine(fullWorkspace, CacheFolder.Replace('/', Path.DirectorySeparatorChar)));
        if (!root.StartsWith(fullWorkspace + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Conversion cache escaped the workspace.");
        return root;
    }
    static string EntryPath(string root, string key)
    {
        if (key == null || key.Length != 64 || key.Any(c => !Uri.IsHexDigit(c))) throw new InvalidDataException("Invalid conversion cache key.");
        return Path.Combine(root, key.ToLowerInvariant());
    }
    static bool IsReparse(string path)
    {
        try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
        catch { return true; }
    }

    public static string GetOrConvert<T>(string workspace, string key, string convertedDirectory,
        Action<string> convert, Func<string, T> parse, CancellationToken token,
        out bool cacheHit, out string outputSHA256, out T parsed)
    {
        if (convert == null) throw new ArgumentNullException("convert");
        if (parse == null) throw new ArgumentNullException("parse");
        cacheHit = false; outputSHA256 = null; parsed = default(T);
        string root;
        try { root = Root(workspace); } catch { root = null; }
        if (root != null)
        {
            CleanupOrphanedTemps(root);
            string restored = null, restoredHash = null;
            try
            {
                token.ThrowIfCancellationRequested();
                if (TryRestore(root, key, convertedDirectory, token, out restored, out restoredHash))
                {
                    parsed = parse(restored); // Identical normal decoder on hit and miss.
                    cacheHit = true; outputSHA256 = restoredHash;
                    return restored;
                }
            }
            catch (OperationCanceledException) { throw; }
            catch
            {
                parsed = default(T); cacheHit = false; outputSHA256 = null;
                try { if (Directory.Exists(convertedDirectory)) Directory.Delete(convertedDirectory, true); } catch { }
                try { string entry = EntryPath(root, key); if (Directory.Exists(entry) && !IsReparse(entry)) Directory.Delete(entry, true); } catch { }
            }
        }

        token.ThrowIfCancellationRequested();
        convert(convertedDirectory);
        token.ThrowIfCancellationRequested();
        string[] daeFiles = Directory.GetFiles(convertedDirectory, "*.dae", SearchOption.TopDirectoryOnly);
        if (daeFiles.Length != 1) throw new InvalidDataException("Scene resource must contain one converted model.");
        string[] files = Directory.GetFiles(convertedDirectory, "*", SearchOption.TopDirectoryOnly);
        long total = 0;
        foreach (string file in files)
        {
            if (IsReparse(file)) throw new InvalidDataException("Unsafe converter output file.");
            total += new FileInfo(file).Length;
        }
        if (files.Length == 0 || files.Length > 64 || total <= 0 || total > MaxEntryBytes) throw new InvalidDataException("Converted scene output is outside the cacheable size bound.");
        parsed = parse(daeFiles[0]);
        SortedDictionary<string, Tuple<long, string>> fileDigests;
        outputSHA256 = BundleDigest(files, out fileDigests);
        if (root != null) TryStore(root, key, files, fileDigests, token);
        return daeFiles[0];
    }

    // Non-generic string adapter keeps the cache's failure and byte-validation paths
    // testable from PowerShell without exposing a test-only storage implementation.
    public static string GetOrConvert(string workspace, string key, string convertedDirectory,
        Action<string> convert, Func<string, string> parse, CancellationToken token,
        out bool cacheHit, out string outputSHA256, out string parsed)
    {
        return GetOrConvert<string>(workspace, key, convertedDirectory, convert, parse, token, out cacheHit, out outputSHA256, out parsed);
    }

    static string BundleDigest(IEnumerable<string> files, out SortedDictionary<string, Tuple<long, string>> fileDigests)
    {
        var identity = new StringBuilder();
        fileDigests = new SortedDictionary<string, Tuple<long, string>>(StringComparer.Ordinal);
        foreach (string file in files.OrderBy(Path.GetFileName, StringComparer.Ordinal))
        {
            byte[] bytes = File.ReadAllBytes(file);
            string name = Path.GetFileName(file), digest = Sha256(bytes);
            fileDigests.Add(name, Tuple.Create(bytes.LongLength, digest));
            identity.Append(name).Append('\t').Append(bytes.LongLength).Append('\t').Append(digest).Append('\n');
        }
        return Sha256Text(identity.ToString());
    }

    static bool TryRestore(string root, string key, string convertedDirectory, CancellationToken token, out string daePath, out string digest)
    {
        daePath = null; digest = null;
        string entry = null;
        try
        {
            token.ThrowIfCancellationRequested();
            entry = EntryPath(root, key);
            if (!Directory.Exists(entry)) return false;
            if (IsReparse(entry)) throw new InvalidDataException("Reparse point cache entry.");
            string payload = Path.Combine(entry, "payload"), metaPath = Path.Combine(entry, "entry.meta");
            if (!Directory.Exists(payload) || IsReparse(payload) || !File.Exists(metaPath) || IsReparse(metaPath)) throw new InvalidDataException("Incomplete conversion cache entry.");
            string[] meta = File.ReadAllLines(metaPath, Encoding.UTF8);
            if (meta.Length < 4 || meta[0] != "dqix-map-conversion-cache" || meta[1] != SchemaVersion.ToString(CultureInfo.InvariantCulture) || meta[2] != key)
                throw new InvalidDataException("Invalid conversion cache metadata.");
            if (meta.Length - 3 > 64) throw new InvalidDataException("Conversion cache file count exceeded.");
            if (Directory.GetDirectories(payload).Length != 0 || Directory.GetFiles(payload).Length != meta.Length - 3)
                throw new InvalidDataException("Unexpected conversion cache payload members.");
            Directory.CreateDirectory(convertedDirectory);
            long total = 0; var restoredFiles = new List<string>(); var bundleIdentity = new StringBuilder();
            for (int i = 3; i < meta.Length; i++)
            {
                string[] fields = meta[i].Split('\t'); long declared;
                if (fields.Length != 3 || String.IsNullOrEmpty(fields[0]) || Path.GetFileName(fields[0]) != fields[0]
                    || fields[0] == "." || fields[0] == ".." || !Int64.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out declared)
                    || declared <= 0 || declared > MaxEntryBytes) throw new InvalidDataException("Invalid conversion cache file record.");
                string source = Path.Combine(payload, fields[0]);
                if (!File.Exists(source) || IsReparse(source)) throw new InvalidDataException("Missing or unsafe cached output file.");
                byte[] bytes = File.ReadAllBytes(source);
                if (bytes.LongLength != declared || !String.Equals(Sha256(bytes), fields[2], StringComparison.Ordinal)) throw new InvalidDataException("Cached output file digest mismatch.");
                total += bytes.LongLength;
                if (total > MaxEntryBytes) throw new InvalidDataException("Cached output size exceeded.");
                bundleIdentity.Append(fields[0]).Append('\t').Append(declared).Append('\t').Append(fields[2]).Append('\n');
                string target = Path.Combine(convertedDirectory, fields[0]); File.WriteAllBytes(target, bytes); restoredFiles.Add(target);
            }
            if (restoredFiles.Count == 0 || restoredFiles.Count(f => String.Equals(Path.GetExtension(f), ".dae", StringComparison.OrdinalIgnoreCase)) != 1)
                throw new InvalidDataException("Cached conversion output must contain one DAE.");
            daePath = restoredFiles.Single(f => String.Equals(Path.GetExtension(f), ".dae", StringComparison.OrdinalIgnoreCase));
            digest = Sha256Text(bundleIdentity.ToString());
            try { Directory.SetLastWriteTimeUtc(entry, DateTime.UtcNow); } catch { }
            return true;
        }
        catch (OperationCanceledException) { throw; }
        catch
        {
            try { if (Directory.Exists(convertedDirectory)) Directory.Delete(convertedDirectory, true); } catch { }
            if (entry != null) try { if (Directory.Exists(entry) && !IsReparse(entry)) Directory.Delete(entry, true); } catch { }
            daePath = null; digest = null; return false;
        }
    }

    static void TryStore(string root, string key, string[] files, SortedDictionary<string, Tuple<long, string>> fileDigests, CancellationToken token)
    {
        string temporary = null;
        try
        {
            token.ThrowIfCancellationRequested();
            string final = EntryPath(root, key);
            Directory.CreateDirectory(root);
            if (IsReparse(root) || Directory.Exists(final)) return;
            temporary = Path.Combine(root, key + ".tmp-" + System.Diagnostics.Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temporary);
            string payload = Path.Combine(temporary, "payload"); Directory.CreateDirectory(payload);
            var records = new StringBuilder("dqix-map-conversion-cache\n").Append(SchemaVersion.ToString(CultureInfo.InvariantCulture)).Append('\n').Append(key).Append('\n');
            foreach (string file in files.OrderBy(Path.GetFileName, StringComparer.Ordinal))
            {
                token.ThrowIfCancellationRequested();
                string name = Path.GetFileName(file); if (String.IsNullOrEmpty(name) || name == "." || name == ".." || IsReparse(file)) throw new InvalidDataException("Unsafe converter output name.");
                Tuple<long, string> identity;
                if (!fileDigests.TryGetValue(name, out identity) || identity.Item1 != new FileInfo(file).Length) throw new InvalidDataException("Converter output changed during cache publication.");
                string target = Path.Combine(payload, name); File.Copy(file, target, false);
                records.Append(name).Append('\t').Append(identity.Item1.ToString(CultureInfo.InvariantCulture)).Append('\t').Append(identity.Item2).Append('\n');
            }
            File.WriteAllText(Path.Combine(temporary, "entry.meta"), records.ToString(), new UTF8Encoding(false));
            token.ThrowIfCancellationRequested();
            Directory.Move(temporary, final); // Atomic publication: readers never see the temporary directory.
            temporary = null;
            Evict(root, final);
        }
        catch (OperationCanceledException) { throw; }
        catch { /* Cache write failures do not make a successful conversion fail. */ }
        finally { if (temporary != null) try { if (Directory.Exists(temporary)) Directory.Delete(temporary, true); } catch { } }
    }

    static void Evict(string root, string newest)
    {
        try
        {
            var entries = new List<Tuple<string, long, DateTime>>(); long total = 0;
            foreach (string directory in Directory.GetDirectories(root))
            {
                string name = Path.GetFileName(directory);
                if (name.Contains(".tmp-")) { if (IsOrphanTemp(name)) try { Directory.Delete(directory, true); } catch { } continue; }
                if (name.Length != 64 || name.Any(c => !Uri.IsHexDigit(c)) || IsReparse(directory)) continue;
                long size = 0;
                foreach (string file in Directory.GetFiles(directory, "*", SearchOption.AllDirectories)) if (!IsReparse(file)) size += new FileInfo(file).Length;
                total += size; entries.Add(Tuple.Create(directory, size, Directory.GetLastWriteTimeUtc(directory)));
            }
            while (entries.Count > EntryLimit || total > BudgetBytes)
            {
                var victim = entries.Where(e => !String.Equals(e.Item1, newest, StringComparison.OrdinalIgnoreCase)).OrderBy(e => e.Item3).FirstOrDefault();
                if (victim == null) break;
                try { Directory.Delete(victim.Item1, true); total -= victim.Item2; entries.Remove(victim); } catch { break; }
            }
        }
        catch { }
    }

    static bool IsOrphanTemp(string name)
    {
        int marker = name.IndexOf(".tmp-", StringComparison.Ordinal);
        if (marker < 0) return false;
        string[] parts = name.Substring(marker + 5).Split('-'); int pid;
        if (parts.Length != 2 || !Int32.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out pid) || pid <= 0) return true;
        try { using (var process = System.Diagnostics.Process.GetProcessById(pid)) return process.HasExited; }
        catch { return true; }
    }

    static void CleanupOrphanedTemps(string root)
    {
        try
        {
            if (!Directory.Exists(root) || IsReparse(root)) return;
            foreach (string directory in Directory.GetDirectories(root))
            {
                string name = Path.GetFileName(directory);
                if (name.Contains(".tmp-") && !IsReparse(directory) && IsOrphanTemp(name))
                    try { Directory.Delete(directory, true); } catch { }
            }
        }
        catch { }
    }
}

// Reads the generated area slices, never runs the generator or guesses a binding.
// Each lookup verifies the slice receipt and the selected original archives before
// allowing the inspector to display associations. No scene conversion is involved.
public static class DqixAreaAssociationReader
{
    public static string ManifestPath(string workspace, string codeDirectory)
    {
        string value = Environment.GetEnvironmentVariable("DQIX_AREA_MODEL_MANIFEST");
        if (!String.IsNullOrEmpty(value)) return value;
        if (!String.IsNullOrEmpty(workspace))
        {
            string candidate = Path.Combine(workspace, "AREA_MODEL_MANIFEST");
            if (Directory.Exists(candidate)) return candidate;
        }
        if (!String.IsNullOrEmpty(codeDirectory))
        {
            string candidate = Path.Combine(codeDirectory, "AREA_MODEL_MANIFEST");
            if (Directory.Exists(candidate)) return candidate;
        }
        return null;
    }
    public sealed class MapLink
    {
        public string Area, Group, MapSource, MapSHA256;
        public MapTarget[] Targets;
    }
    public sealed class MapTarget
    {
        public string Area, Group, Blocker;
        public bool Supported;
    }
    static Dictionary<string, object> Object(object value)
    {
        var map = value as Dictionary<string, object>;
        if (map == null) throw new InvalidDataException("Invalid area association manifest object.");
        return map;
    }
    static string Text(Dictionary<string, object> map, string key)
    {
        object value;
        if (!map.TryGetValue(key, out value) || !(value is string) || String.IsNullOrEmpty((string)value))
            throw new InvalidDataException("Missing area association field: " + key);
        return (string)value;
    }
    static string Root(string workspace, string output)
    {
        if (String.IsNullOrEmpty(output)) output = Path.Combine(workspace, "AREA_MODEL_MANIFEST");
        else if (!Path.IsPathRooted(output)) output = Path.Combine(workspace, output);
        string path = Path.GetFullPath(output);
        if (path.StartsWith(@"\\", StringComparison.Ordinal) || path.IndexOf(':', 2) >= 0)
            throw new InvalidDataException("Area manifest must be on a local filesystem.");
        string inputs = Path.GetFullPath(Path.Combine(workspace, "UNPACKED")).TrimEnd('\\');
        if (path.Equals(inputs, StringComparison.OrdinalIgnoreCase) || path.StartsWith(inputs + "\\", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Area manifest cannot be inside the original inputs.");
        DqixViewerStartup.NoLinks(path);
        if (File.Exists(Path.Combine(path, "INCOMPLETE.txt"))) throw new InvalidDataException("Area manifest is incomplete.");
        return path;
    }
    static Dictionary<string, object> Read(string file, int limit, CancellationToken token)
    {
        DqixViewerStartup.NoLinks(file);
        using (var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            if (input.Length <= 0 || input.Length > limit) throw new InvalidDataException("Area manifest size limit.");
            byte[] bytes = new byte[(int)input.Length]; int used = 0;
            while (used < bytes.Length)
            {
                token.ThrowIfCancellationRequested(); int n = input.Read(bytes, used, Math.Min(65536, bytes.Length - used));
                if (n <= 0) throw new InvalidDataException("Truncated area manifest."); used += n;
            }
            var serializer = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = limit, RecursionLimit = 32 };
            string json = Encoding.UTF8.GetString(bytes);
            if (json.Length > 0 && json[0] == '\ufeff') json = json.Substring(1);
            return Object(serializer.DeserializeObject(json));
        }
    }
    static Dictionary<string, object> Summary(string root, CancellationToken token)
    {
        var summary = Read(Path.Combine(root, "dqix-area-model-manifest-summary.json"), 2 * 1024 * 1024, token);
        if (!Convert.ToInt32(summary["SchemaVersion"]).Equals(1) || Text(summary, "Version") != "dqix-area-model-manifest-1" ||
            !Text(summary, "AssociationBasis").StartsWith("Declarations only:", StringComparison.Ordinal))
            throw new InvalidDataException("Unsupported area association manifest.");
        return summary;
    }
    public static string[] Areas(string workspace, string output, CancellationToken token)
    {
        var summary = Summary(Root(workspace, output), token);
        var entries = summary["Areas"] as object[];
        if (entries == null || entries.Length > 2000) throw new InvalidDataException("Area association inventory limit.");
        return entries.Select(a => Text(Object(a), "Area")).ToArray();
    }
    sealed class MinimapLinksCache
    {
        public string Path, SHA256;
        public Dictionary<string, List<string>> ByObg;
    }
    static readonly object minimapCacheGate = new object();
    static MinimapLinksCache minimapLinksCache;
    static bool SafeAssociationName(string value)
    {
        return !String.IsNullOrEmpty(value) && System.Text.RegularExpressions.Regex.IsMatch(value, "^[A-Za-z0-9_]+$");
    }
    static void AddUniqueName(List<string> values, string value)
    {
        if (!values.Exists(delegate(string existing) { return String.Equals(existing, value, StringComparison.OrdinalIgnoreCase); })) values.Add(value);
    }
    // Reads the retail minimap loader scripts (.bmmp in data/pack_lv5/minimap.gp2). Each script names
    // the OBG texture it loads (0x66, and 0x6E for an alternate map) and the area names it serves
    // (its own filename plus the 0x70 map table). It also keeps the map IDs from 0x6B/0x6C, which
    // prove which 3D maps draw on that mini-map (see AddDatCodeLinks). This is the game's own 3D-area
    // association evidence, not a filename or spelling guess. Cached by file SHA-256; returns null when
    // the archive is absent so small synthetic fixtures without pack_lv5 can still use the documented
    // BMBL-group fallback.
    static Dictionary<string, List<string>> ReadMinimapLinks(string workspace, CancellationToken token)
    {
        string path = DqixModelResources.LocalPath(workspace, @"UNPACKED\data\data\pack_lv5\minimap.gp2");
        if (String.IsNullOrEmpty(path) || !File.Exists(path)) return null;
        token.ThrowIfCancellationRequested();
        byte[] bytes = File.ReadAllBytes(path);
        string sha = DqixAssetContainers.Hash(bytes);
        lock (minimapCacheGate)
        {
            if (minimapLinksCache != null && minimapLinksCache.Path == path && minimapLinksCache.SHA256 == sha) return minimapLinksCache.ByObg;
        }
        DqixGpcVerifier.Archive archive = DqixGpcVerifier.Read(bytes);
        Dictionary<string, List<string>> byObg = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, List<string>> bmmpObgs = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, List<int>> bmmpMapIds = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
        foreach (DqixGpcVerifier.Member member in archive.Members)
        {
            token.ThrowIfCancellationRequested();
            string name = member.Name.Replace('\\', '/');
            if (!name.EndsWith(".bmmp", StringComparison.OrdinalIgnoreCase)) continue;
            string stem = Path.GetFileNameWithoutExtension(name);
            if (!SafeAssociationName(stem)) continue;
            List<DqixAreaScenes.Instruction> instructions;
            try { instructions = DqixAreaScenes.ReadScript(member.Data); }
            catch (InvalidDataException error) { throw new InvalidDataException("Minimap script " + name + " cannot be read: " + error.Message); }
            List<string> obgs = new List<string>();
            List<string> areaRefs = new List<string>();
            List<int> mapIds = new List<int>();
            AddUniqueName(areaRefs, stem);
            foreach (DqixAreaScenes.Instruction instruction in instructions)
            {
                if (instruction.Args == null) continue;
                if ((instruction.Opcode == 0x66 || instruction.Opcode == 0x6E) && instruction.Args.Length >= 2)
                {
                    string obg = instruction.Args[1] as string;
                    if (SafeAssociationName(obg)) AddUniqueName(obgs, obg);
                }
                else if (instruction.Opcode == 0x70 && instruction.Args.Length >= 2)
                {
                    // 0x70 carries [map id, area name] pairs starting at argument 0.
                    for (int i = 1; i < instruction.Args.Length; i += 2)
                    {
                        string areaRef = instruction.Args[i] as string;
                        if (SafeAssociationName(areaRef)) AddUniqueName(areaRefs, areaRef);
                    }
                }
                else if ((instruction.Opcode == 0x6B || instruction.Opcode == 0x6C) && instruction.Args.Length >= 1)
                {
                    // ARM9 bmmp handlers: 0x6B at 0x201f660 stores its argc u16 map IDs at node +4;
                    // 0x6C at 0x201f728 requires argc >= 3 and stores map IDs from argument 2 at +4.
                    int first = instruction.Opcode == 0x6C ? 2 : 0;
                    for (int i = first; i < instruction.Args.Length; i++)
                    {
                        if (!(instruction.Args[i] is int)) continue;
                        int mapId = (int)instruction.Args[i];
                        if (mapId < 0 || mapId > 65535 || mapIds.Contains(mapId)) continue;
                        mapIds.Add(mapId);
                    }
                }
            }
            if (obgs.Count == 0) continue;
            bmmpObgs[stem] = obgs;
            if (mapIds.Count > 0) bmmpMapIds[stem] = mapIds;
            foreach (string obg in obgs)
            {
                List<string> refs;
                if (!byObg.TryGetValue(obg, out refs)) { refs = new List<string>(); byObg.Add(obg, refs); }
                foreach (string areaRef in areaRefs) AddUniqueName(refs, areaRef);
            }
        }
        AddDatCodeLinks(workspace, byObg, bmmpObgs, bmmpMapIds, token);
        lock (minimapCacheGate) minimapLinksCache = new MinimapLinksCache { Path = path, SHA256 = sha, ByObg = byObg };
        return byObg;
    }
    // Loader proof for the .dat-selected mini-map, in USA ARM9 addresses from dqix-decomp:
    // Zone3D.h has substruct_c_ at +0xC; buffer3 (the map code) is +0x26. Zone3D::SwitchZone
    // (func_0201383c) sets unknown_424_=1 and queues data/map/maplist9.bin via literal 0x20ef0f0
    // at 0x2013b34..0x2013b40. Its func_02099950 lookup uses map ID at entry+0 and returns the
    // area code (mapShortName_) at entry+5, which Zone3D.h says names data/map/%s.ambl. In
    // overlay_0017 the field loop calls func_02012fe4 at 0x21b7e14, then passes that Zone3D*
    // (r6 = 0x20fb3f0) to func_02015438 at 0x21b7e54. func_02015438 calls func_02013e18 at
    // 0x2015464, which calls func_02014108 at 0x2013e44. For the .dat member, func_02014108 calls
    // func_0205e104 at 0x20142a8 with r0 = Zone3D+0xC; func_0205e104 stores that pointer at
    // [0x2108740+4] (0x205e124..0x205e130). The .dat script opcode 0x68 handler at 0x205e084 does
    // strcpy([0x2108740+4]+0x1A, arg) = Zone3D+0x26. The minimap loader func_02020b98 reads
    // func_02012fe4()+0x26 at 0x2020bb4..0x2020bc0 to format "%s.bmmp" and queues that minimap.gp2
    // member. Finally .bmmp opcodes 0x6B (0x201f660) / 0x6C (0x201f728) register map IDs at state
    // +0x754; func_02026bdc matches the current map ID there and makes that picture visible. Thus a
    // maplist9 0x67 row whose map ID is in 0x6B/0x6C and whose .dat 0x68 code equals the .bmmp stem
    // proves the area uses that .bmmp's 0x66/0x6E OBGs. Missing/ambiguous files add no link.
    static string ReadAreaMapCode(string mapRoot, string area, CancellationToken token)
    {
        string path = DqixAreaScenes.ResolveAmblPath(mapRoot, area, token);
        if (String.IsNullOrEmpty(path) || !File.Exists(path)) return null;
        DqixAreaScenes.Archive archive;
        try { archive = DqixAreaScenes.ReadArchive(path, token); }
        catch (InvalidDataException) { return null; }
        catch (IOException) { return null; }
        int datMembers = 0;
        string code = null;
        int codes = 0;
        foreach (DqixAreaScenes.Member member in archive.Members.Values)
        {
            token.ThrowIfCancellationRequested();
            if (!member.Name.EndsWith(".dat", StringComparison.Ordinal)) continue;
            datMembers++;
            if (datMembers != 1) return null;
            List<DqixAreaScenes.Instruction> script;
            try { script = DqixAreaScenes.ReadScript(member.Data); }
            catch (InvalidDataException) { return null; }
            foreach (DqixAreaScenes.Instruction instruction in script)
            {
                if (instruction.Opcode != 0x68) continue;
                if (instruction.Args == null || instruction.Args.Length < 1 || !(instruction.Args[0] is string)) return null;
                string value = (string)instruction.Args[0];
                if (!SafeAssociationName(value)) return null;
                if (code != null && !String.Equals(code, value, StringComparison.Ordinal)) return null;
                code = value;
                codes++;
            }
        }
        if (datMembers != 1 || codes != 1) return null;
        return code;
    }
    static void AddDatCodeLinks(string workspace, Dictionary<string, List<string>> byObg,
        Dictionary<string, List<string>> bmmpObgs, Dictionary<string, List<int>> bmmpMapIds, CancellationToken token)
    {
        if (bmmpObgs.Count == 0 || bmmpMapIds.Count == 0) return;
        string mapListPath = DqixModelResources.LocalPath(workspace, @"UNPACKED\data\data\map\maplist9.bin");
        if (!File.Exists(mapListPath)) return;
        if (new FileInfo(mapListPath).Length <= 0 || new FileInfo(mapListPath).Length > 2 * 1024 * 1024) return;
        byte[] mapList = File.ReadAllBytes(mapListPath);
        List<DqixAreaScenes.Instruction> rows;
        try { rows = DqixAreaScenes.ReadScript(mapList); }
        catch (InvalidDataException) { return; }
        Dictionary<string, List<int>> idsByArea = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
        foreach (DqixAreaScenes.Instruction row in rows)
        {
            if (row.Opcode != 0x67 || row.Args == null || row.Args.Length != 22) continue;
            if (!(row.Args[0] is int) || !(row.Args[4] is string) || !(row.Args[11] is string)) continue;
            int id = (int)row.Args[0];
            string area = (string)row.Args[4];
            if (id < 0 || id > 65535 || !SafeAssociationName(area) || !SafeAssociationName((string)row.Args[11])) continue;
            List<int> ids;
            if (!idsByArea.TryGetValue(area, out ids)) { ids = new List<int>(); idsByArea.Add(area, ids); }
            if (!ids.Contains(id)) ids.Add(id);
        }
        if (idsByArea.Count == 0) return;
        Dictionary<int, List<string>> areasById = new Dictionary<int, List<string>>();
        foreach (KeyValuePair<string, List<int>> pair in idsByArea)
        {
            if (pair.Value.Count != 1) continue;
            int id = pair.Value[0];
            List<string> names;
            if (!areasById.TryGetValue(id, out names)) { names = new List<string>(); areasById.Add(id, names); }
            if (!names.Exists(delegate(string existing) { return String.Equals(existing, pair.Key, StringComparison.OrdinalIgnoreCase); })) names.Add(pair.Key);
        }
        if (areasById.Count == 0) return;
        string mapRoot;
        try { mapRoot = DqixAreaScenes.MapFolder(workspace); }
        catch (DirectoryNotFoundException) { return; }
        catch (IOException) { return; }
        foreach (KeyValuePair<string, List<string>> pair in bmmpObgs)
        {
            token.ThrowIfCancellationRequested();
            List<int> ids;
            if (!bmmpMapIds.TryGetValue(pair.Key, out ids) || ids.Count == 0) continue;
            List<string> obgs = pair.Value;
            if (obgs.Count == 0) continue;
            List<string> candidates = new List<string>();
            foreach (int id in ids)
            {
                List<string> names;
                if (!areasById.TryGetValue(id, out names)) continue;
                foreach (string name in names) AddUniqueName(candidates, name);
            }
            foreach (string area in candidates)
            {
                token.ThrowIfCancellationRequested();
                bool already = true;
                foreach (string obg in obgs)
                {
                    List<string> refs;
                    if (!byObg.TryGetValue(obg, out refs) || !refs.Exists(delegate(string existing) { return String.Equals(existing, area, StringComparison.OrdinalIgnoreCase); })) { already = false; break; }
                }
                if (already) continue;
                string code = ReadAreaMapCode(mapRoot, area, token);
                if (code == null || !String.Equals(code, pair.Key, StringComparison.OrdinalIgnoreCase)) continue;
                foreach (string obg in obgs)
                {
                    List<string> refs;
                    if (!byObg.TryGetValue(obg, out refs)) { refs = new List<string>(); byObg.Add(obg, refs); }
                    AddUniqueName(refs, area);
                }
            }
        }
    }
    // Location OBGs resolve from the minimap loader scripts when minimap.gp2 is present. Without that
    // archive (synthetic fixtures), the earlier exact BMBL ...00 group rule remains as a fallback.
    // Three retail exceptions are pinned to exact source hashes below. Multiple real targets remain
    // choices, and blocked targets only open source evidence. UI-only OBGs and unfamiliar names never
    // get guessed links.
    public static MapLink ResolveMap(string workspace, string output, string source, string hash, CancellationToken token)
    {
        const string prefix = @"data\pack_lv5\minimap.gp2 > ";
        if (source == null || !source.StartsWith(prefix, StringComparison.Ordinal) || !source.EndsWith(".obg", StringComparison.Ordinal) ||
            hash == null || !System.Text.RegularExpressions.Regex.IsMatch(hash, "^[a-fA-F0-9]{64}$")) return null;
        string stem = source.Substring(prefix.Length, source.Length - prefix.Length - 4);
        string fingerprint = hash.ToLowerInvariant(); string group = null;
        bool world = stem == "O00M0001" && fingerprint == "175420712aa3d82da6ee65ba3277733d5f4b711b30469df9f67857b8ddb07d88";
        if (stem == "D01M0101_MG" && fingerprint != "ab1a4fc5a438fddedc1e0d9dbe9412802b1f02bc5b4b1fcf452961689d946fed") return null;
        if (stem == "F38M0001" && fingerprint != "f31d2c966dd573f6071858bccc9dbeb61e47b049b05ef63973975e5627a05597") return null;
        if (stem == "D01M0101_MG" && fingerprint == "ab1a4fc5a438fddedc1e0d9dbe9412802b1f02bc5b4b1fcf452961689d946fed") group = "D01M0100";
        else if (stem == "F38M0001" && fingerprint == "f31d2c966dd573f6071858bccc9dbeb61e47b049b05ef63973975e5627a05597") group = "F38M00000";
        else if (System.Text.RegularExpressions.Regex.IsMatch(stem, "^[A-Za-z0-9]{3}M[0-9]{2}(00|01)$")) group = stem.Substring(0, 6) + "00";
        var summary = Summary(Root(workspace, output), token);
        var entries = summary["Areas"] as object[];
        if (entries == null || entries.Length > 2000) throw new InvalidDataException("Area association inventory limit.");
        Dictionary<string, List<string>> minimapLinks = world ? null : ReadMinimapLinks(workspace, token);
        if (!world && minimapLinks == null && group == null) return null;
        List<string> linkedAreas = null;
        if (!world && minimapLinks != null)
        {
            if (!minimapLinks.TryGetValue(stem, out linkedAreas) || linkedAreas.Count == 0) return null;
        }
        var targets = new List<MapTarget>();
        foreach (object value in entries)
        {
            var entry = Object(value); object supported, groups;
            if (!entry.TryGetValue("Supported", out supported) || !(supported is bool) ||
                !entry.TryGetValue("Groups", out groups) || !(groups is object[])) continue;
            string area = Text(entry, "Area");
            string matchedGroup = null;
            if (world)
            {
                if (area != "O00a" && area != "O00b") continue;
                if (!((object[])groups).Any(g => g is string && (string)g == area)) continue;
                matchedGroup = area;
            }
            else if (minimapLinks != null)
            {
                if (!linkedAreas.Exists(delegate(string candidate) { return String.Equals(candidate, area, StringComparison.OrdinalIgnoreCase); })) continue;
                foreach (object g in (object[])groups)
                    if (g is string && !String.IsNullOrEmpty((string)g)) { matchedGroup = (string)g; break; }
                if (matchedGroup == null) continue;
            }
            else
            {
                if (group == null || !((object[])groups).Any(g => g is string && (string)g == group)) continue;
                matchedGroup = group;
            }
            object blockers; entry.TryGetValue("Blockers", out blockers);
            var reasons = blockers as object[];
            targets.Add(new MapTarget { Area = area, Group = matchedGroup, Supported = (bool)supported,
                Blocker = reasons != null && reasons.Length > 0 ? Convert.ToString(reasons[0]) : null });
        }
        if (targets.Count == 0 || targets.Count > 64 || (world && (targets.Count != 2 ||
            targets[0].Area != "O00a" || targets[1].Area != "O00b"))) return null;
        return new MapLink { Area = targets.Count == 1 ? targets[0].Area : null, Group = targets.Count == 1 ? targets[0].Group : null,
            Targets = targets.ToArray(), MapSource = source, MapSHA256 = fingerprint };
    }
    // Plain reason why map links cannot be resolved, or null when a completed manifest is readable.
    // A missing or broken manifest is a workspace condition, not a missing match for one map.
    public static string LinkUnavailableReason(string workspace, string output)
    {
        string root;
        try { root = Root(workspace, output); }
        catch (Exception error)
        {
            return "AREA_MODEL_MANIFEST cannot be used: " + error.Message +
                " Check the workspace map data and reopen the viewer.";
        }
        string summary = Path.Combine(root, "dqix-area-model-manifest-summary.json");
        if (!Directory.Exists(root) || !File.Exists(summary))
        {
            string unpacked = String.IsNullOrEmpty(workspace) ? "UNPACKED" : Path.Combine(Path.GetFullPath(workspace), "UNPACKED");
            return "AREA_MODEL_MANIFEST is missing and could not be built automatically. Check that \"" + unpacked +
                "\" has .amdj and .ambl files under data\\data\\map, then reopen the viewer. Expected manifest folder: \"" + root + "\".";
        }
        try { Summary(root, CancellationToken.None); return null; }
        catch (Exception error)
        {
            return "AREA_MODEL_MANIFEST cannot be read: " + error.Message +
                " The viewer could not build a usable manifest automatically. Check the workspace map data and reopen the viewer. Expected manifest folder: \"" + root + "\".";
        }
    }
    static bool ManifestMapPathMatches(string stored, string resolved)
    {
        if (String.IsNullOrEmpty(stored) || String.IsNullOrEmpty(resolved)) return false;
        if (Path.IsPathRooted(stored))
            return String.Equals(Path.GetFullPath(stored), Path.GetFullPath(resolved), StringComparison.OrdinalIgnoreCase);
        string relative = stored.Replace((char)92, '/').TrimStart('/');
        if (relative.IndexOf("..", StringComparison.Ordinal) >= 0) return false;
        if (!relative.StartsWith("UNPACKED/data/data/map/", StringComparison.OrdinalIgnoreCase)) return false;
        string full = Path.GetFullPath(resolved).Replace((char)92, '/');
        return full.EndsWith("/" + relative, StringComparison.OrdinalIgnoreCase);
    }
    public static Dictionary<string, object> Area(string workspace, string output, string area, CancellationToken token)
    {
        if (String.IsNullOrEmpty(area) || !System.Text.RegularExpressions.Regex.IsMatch(area, "^[A-Za-z0-9_]+$"))
            throw new InvalidDataException("Unsafe area association name.");
        string root = Root(workspace, output);
        var summary = Summary(root, token);
        var receipts = Object(summary["AreaFiles"]); object receipt;
        if (!receipts.TryGetValue(area, out receipt) || !(receipt is string) || ((string)receipt).Length != 64)
            throw new InvalidDataException("Area is not included in this manifest: " + area);
        string file = Path.Combine(root, "areas", area + ".json");
        if (DqixModelResources.Hash(file, token) != (string)receipt) throw new InvalidDataException("Area association slice changed: " + area);
        var slice = Read(file, 2 * 1024 * 1024, token);
        if (Convert.ToInt32(slice["SchemaVersion"]) != 1 || Text(slice, "Version") != Text(summary, "Version") ||
            Text(slice, "AssociationBasis") != Text(summary, "AssociationBasis")) throw new InvalidDataException("Area association slice version mismatch.");
        var entry = Object(slice["Area"]);
        if (Text(entry, "Area") != area) throw new InvalidDataException("Area association slice identity mismatch.");
        string map = DqixModelResources.LocalPath(workspace, @"UNPACKED\data\data\map");
        string amdj = DqixModelResources.LocalPath(map, area + ".amdj");
        if (DqixModelResources.Hash(amdj, token) != Text(entry, "AmdjSHA256")) throw new InvalidDataException("AMDJ changed since the area manifest was generated.");
        object amblHash;
        if (entry.TryGetValue("AmblSHA256", out amblHash) && amblHash != null)
        {
            string ambl = DqixAreaScenes.ResolveAmblPath(map, area, token);
            if (ambl == null || !ManifestMapPathMatches(Text(entry, "AmblPath"), ambl))
                throw new InvalidDataException("AMBL companion selection differs from the area manifest.");
            if (DqixModelResources.Hash(ambl, token) != Text(entry, "AmblSHA256")) throw new InvalidDataException("AMBL changed since the area manifest was generated.");
        }
        else if (DqixAreaScenes.ResolveAmblPath(map, area, token) != null) throw new InvalidDataException("AMBL appeared since the area manifest was generated.");
        if (DqixModelResources.Hash(file, token) != (string)receipt) throw new InvalidDataException("Area association slice changed during inspection.");
        return slice;
    }
}

// Local, dependency-free display palette for the standalone area windows. Keep this file
// independent of the viewer: the same source is used by helper/test compilations, so the palette
// deliberately mirrors DqixViewerTheme's dark values instead of referencing it. Display-only: no
// scene, archive, manifest or export data is touched by theming. The 3D viewport keeps its fixed
// inspection canvas color in both themes.
sealed class DqixAreaTheme
{
    public static readonly DqixAreaTheme Light = new DqixAreaTheme(false);
    public static readonly DqixAreaTheme Dark = new DqixAreaTheme(true);
    public bool IsDark { get; private set; }
    DqixAreaTheme(bool dark) { IsDark = dark; }
    public static DqixAreaTheme For(bool dark) { return dark ? Dark : Light; }

    public Color Window { get { return IsDark ? Color.FromArgb(32, 34, 40) : System.Drawing.SystemColors.Control; } }
    public Color Field { get { return IsDark ? Color.FromArgb(38, 41, 47) : System.Drawing.SystemColors.Window; } }
    public Color ControlSurface { get { return IsDark ? Color.FromArgb(52, 56, 64) : System.Drawing.SystemColors.Control; } }
    public Color Text { get { return IsDark ? Color.FromArgb(230, 232, 236) : System.Drawing.SystemColors.ControlText; } }
    public Color Border { get { return IsDark ? Color.FromArgb(80, 86, 96) : System.Drawing.SystemColors.ControlDark; } }
    public Color SelectionBack { get { return IsDark ? Color.FromArgb(64, 96, 140) : System.Drawing.SystemColors.Highlight; } }
    public Color SelectionText { get { return IsDark ? Color.White : System.Drawing.SystemColors.HighlightText; } }
    public Color Hover { get { return IsDark ? Color.FromArgb(70, 76, 86) : System.Drawing.SystemColors.ControlLight; } }
    public Color Pressed { get { return IsDark ? Color.FromArgb(90, 100, 115) : System.Drawing.SystemColors.ControlDark; } }

    public void Apply(Forms.Control root)
    {
        if (root == null) return;
        // The viewport owns its dark inspection canvas; never recolor the rendered pixels.
        if (root is Forms.PictureBox) return;
        ApplyControl(root);
        foreach (Forms.Control child in root.Controls) Apply(child);
    }

    void ApplyControl(Forms.Control control)
    {
        Forms.Form form = control as Forms.Form;
        if (form != null) { form.BackColor = Window; form.ForeColor = Text; return; }
        Forms.SplitContainer split = control as Forms.SplitContainer;
        if (split != null) { split.BackColor = Window; split.Panel1.BackColor = Window; split.Panel2.BackColor = Window; return; }
        Forms.TableLayoutPanel table = control as Forms.TableLayoutPanel;
        if (table != null) { table.BackColor = Window; table.ForeColor = Text; return; }
        Forms.FlowLayoutPanel flow = control as Forms.FlowLayoutPanel;
        if (flow != null) { flow.BackColor = Window; flow.ForeColor = Text; return; }
        Forms.GroupBox group = control as Forms.GroupBox;
        if (group != null) { group.BackColor = Window; group.ForeColor = Text; return; }
        Forms.Panel panel = control as Forms.Panel;
        if (panel != null) { panel.BackColor = Window; panel.ForeColor = Text; return; }
        Forms.Button button = control as Forms.Button;
        if (button != null) { ApplyButton(button); return; }
        Forms.Label label = control as Forms.Label;
        if (label != null) { label.BackColor = Color.Transparent; label.ForeColor = Text; return; }
        Forms.TextBox text = control as Forms.TextBox;
        if (text != null) { text.BackColor = Field; text.ForeColor = Text; text.BorderStyle = IsDark ? Forms.BorderStyle.FixedSingle : Forms.BorderStyle.Fixed3D; return; }
        Forms.ComboBox combo = control as Forms.ComboBox;
        if (combo != null) { combo.FlatStyle = IsDark ? Forms.FlatStyle.Flat : Forms.FlatStyle.Standard; combo.BackColor = Field; combo.ForeColor = Text; return; }
        Forms.ListBox list = control as Forms.ListBox;
        if (list != null) { list.BackColor = Field; list.ForeColor = Text; return; }
        Forms.ListView view = control as Forms.ListView;
        if (view != null) { view.BackColor = Field; view.ForeColor = Text; return; }
        Forms.NumericUpDown number = control as Forms.NumericUpDown;
        if (number != null) { number.BackColor = Field; number.ForeColor = Text; return; }
    }

    void ApplyButton(Forms.Button button)
    {
        if (IsDark)
        {
            button.FlatStyle = Forms.FlatStyle.Flat;
            button.UseVisualStyleBackColor = false;
            button.BackColor = ControlSurface;
            button.ForeColor = Text;
            button.FlatAppearance.BorderColor = Border;
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.MouseOverBackColor = Hover;
            button.FlatAppearance.MouseDownBackColor = Pressed;
        }
        else
        {
            button.FlatStyle = Forms.FlatStyle.Standard;
            button.BackColor = System.Drawing.SystemColors.Control;
            button.ForeColor = System.Drawing.SystemColors.ControlText;
            button.FlatAppearance.BorderColor = Color.Empty;
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.MouseOverBackColor = Color.Empty;
            button.FlatAppearance.MouseDownBackColor = Color.Empty;
            button.UseVisualStyleBackColor = true;
        }
    }
}

public sealed class DqixAreaAssociationsForm : Forms.Form
{
    readonly string workspace, output, initialArea;
    readonly Forms.ComboBox areas = new Forms.ComboBox { Name = "AssociationArea", DropDownStyle = Forms.ComboBoxStyle.DropDownList, Width = 150 };
    readonly Forms.ListView models = new Forms.ListView { Name = "AssociationModels", Dock = Forms.DockStyle.Fill, View = Forms.View.Details, FullRowSelect = true, HideSelection = false };
    readonly Forms.TextBox details = new Forms.TextBox { Name = "AssociationDetails", Dock = Forms.DockStyle.Fill, Multiline = true, ReadOnly = true, WordWrap = false, ScrollBars = Forms.ScrollBars.Both };
    readonly Forms.Label status = new Forms.Label { Name = "AssociationStatus", AutoSize = true };
    CancellationTokenSource pending;
    int generation;
    bool initialized, changing, explicitSelection;
    bool darkMode;
    public string StatusText { get { return status.Text; } }
    public bool DarkMode
    {
        get { return darkMode; }
        set { if (darkMode == value) return; darkMode = value; DqixAreaTheme.For(darkMode).Apply(this); }
    }
    public DqixAreaAssociationsForm(string workspace, string output, string initialArea)
    {
        this.workspace = workspace; this.output = output; this.initialArea = initialArea;
        Name = "AreaAssociations"; Text = "DQIX area model associations - declarations only";
        Width = 1000; Height = 690; MinimumSize = new System.Drawing.Size(680, 420);
        var layout = new Forms.TableLayoutPanel { Dock = Forms.DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        layout.RowStyles.Add(new Forms.RowStyle(Forms.SizeType.AutoSize));
        layout.RowStyles.Add(new Forms.RowStyle(Forms.SizeType.Percent, 100));
        layout.RowStyles.Add(new Forms.RowStyle(Forms.SizeType.AutoSize));
        var toolbar = new Forms.FlowLayoutPanel { Dock = Forms.DockStyle.Fill, AutoSize = true };
        var retry = new Forms.Button { Name = "ReloadAssociations", Text = "Reload", AutoSize = true };
        toolbar.Controls.AddRange(new Forms.Control[] { areas, retry,
            new Forms.Label { Text = "Read-only manifest; no filename guessing or scene conversion", AutoSize = true, Padding = new Forms.Padding(8, 6, 0, 0) } });
        layout.Controls.Add(toolbar, 0, 0);
        var split = new Forms.SplitContainer { Dock = Forms.DockStyle.Fill, Orientation = Forms.Orientation.Horizontal, SplitterDistance = 335 };
        models.Columns.Add("Status", 105); models.Columns.Add("Kind", 85); models.Columns.Add("Model / resource", 165);
        models.Columns.Add("Stored member", 200); models.Columns.Add("BMBL group / BMDJ script", 295);
        split.Panel1.Controls.Add(models); split.Panel2.Controls.Add(details); layout.Controls.Add(split, 0, 1);
        status.Text = "Select an area to verify its original archives and manifest slice.";
        layout.Controls.Add(status, 0, 2); Controls.Add(layout);
        models.SelectedIndexChanged += delegate { ShowSelection(); };
        areas.SelectedIndexChanged += delegate { if (!changing && areas.SelectedItem != null) LoadArea((string)areas.SelectedItem); };
        retry.Click += delegate { if (areas.SelectedItem != null) LoadArea((string)areas.SelectedItem); };
        Shown += delegate
        {
            try
            {
                InitializeAreas();
                if (areas.Items.Count > 0 && !explicitSelection) SelectArea(areas.Items.Contains(initialArea) ? initialArea : (string)areas.Items[0]);
                else if (areas.SelectedItem != null && pending == null) LoadArea((string)areas.SelectedItem);
            }
            catch (Exception error) { status.Text = "Manifest unavailable: " + error.Message + " Check the workspace map data and reopen the viewer."; }
        };
    }
    void InitializeAreas()
    {
        if (initialized) return;
        changing = true;
        try { areas.Items.AddRange(DqixAreaAssociationReader.Areas(workspace, output, CancellationToken.None).Cast<object>().ToArray()); }
        finally { changing = false; }
        initialized = true;
    }
    public void SelectArea(string area)
    {
        InitializeAreas();
        if (!areas.Items.Contains(area)) throw new InvalidDataException("Area is not included in this association manifest: " + area);
        explicitSelection = true;
        changing = true;
        try { areas.SelectedItem = area; }
        finally { changing = false; }
        if (IsHandleCreated) LoadArea(area);
    }
    static Dictionary<string, object> Map(object value) { return value as Dictionary<string, object> ?? new Dictionary<string, object>(); }
    static object[] Array(Dictionary<string, object> map, string name)
    {
        object value; return map.TryGetValue(name, out value) ? value as object[] ?? new object[0] : new object[0];
    }
    static string Value(Dictionary<string, object> map, string name)
    {
        object value; return map.TryGetValue(name, out value) && value != null ? Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) : "";
    }
    void LoadArea(string area)
    {
        if (pending != null) pending.Cancel();
        var request = new CancellationTokenSource(); pending = request;
        CancellationToken token = request.Token;
        int current = ++generation;
        models.Items.Clear(); details.Clear(); status.Text = "Verifying " + area + " against the completed manifest and original archives...";
        System.Threading.Tasks.Task.Factory.StartNew(delegate
        {
            Dictionary<string, object> slice = null; Exception error = null;
            try { slice = DqixAreaAssociationReader.Area(workspace, output, area, token); }
            catch (Exception failure) { error = failure; }
            try { BeginInvoke(new Action(delegate
            {
                if (IsDisposed || current != generation) { request.Dispose(); return; }
                pending = null; request.Dispose();
                if (error != null) { status.Text = "Associations unavailable: " + error.Message; return; }
                Present(slice);
            })); }
            catch (InvalidOperationException) { request.Dispose(); }
        });
    }
    void Present(Dictionary<string, object> slice)
    {
        var area = Map(slice["Area"]);
        var index = new Dictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);
        foreach (object item in Array(slice, "ModelIndex"))
        {
            var entry = Map(item); index[Value(entry, "DecodedSHA256")] = entry;
        }
        models.BeginUpdate();
        try
        {
            foreach (object item in Array(area, "Declarations"))
            {
                var declaration = Map(item); var member = Map(declaration.ContainsKey("Member") ? declaration["Member"] : null);
                string kind = Value(declaration, "Kind"), unavailable = Value(declaration, "Unavailable");
                string state = kind == "collision" ? "collision" : member.Count == 0 ? "missing" : unavailable.Length > 0 ? "unavailable" : "declared";
                var row = new Forms.ListViewItem(new[] { state, kind, Value(declaration, "Name"), Value(member, "Name"), Value(declaration, "Group") + " / " + Value(declaration, "Script") });
                row.Tag = new object[] { declaration, index }; models.Items.Add(row);
            }
            foreach (object item in Array(area, "Unattached"))
            {
                var member = Map(item); string hash = Value(member, "DecodedSHA256");
                var row = new Forms.ListViewItem(new[] { Value(area, "Supported") == "True" ? "unattached" : "blocked", "stored only", "", Value(member, "Name"), "No matched BMDJ declaration" });
                row.Tag = new object[] { member, index }; models.Items.Add(row);
            }
        }
        finally { models.EndUpdate(); }
        var counts = Map(area["Counts"]);
        status.Text = Value(area, "Area") + ": " + Value(counts, "Declarations") + " declarations, " +
            Value(counts, "UnattachedModels") + " unattached models; " + (Value(area, "Supported") == "True" ? "supported" : "blocked") +
            ". Select a row for source hashes, companions and cross-map occurrences.";
        var blockers = Array(area, "Blockers");
        if (blockers.Length > 0) details.Text = "Blocked / limited: " + String.Join(" | ", blockers.Select(x => Convert.ToString(x)).ToArray());
    }
    void ShowSelection()
    {
        if (models.SelectedItems.Count != 1) return;
        var parts = (object[])models.SelectedItems[0].Tag;
        var item = Map(parts[0]); var index = (Dictionary<string, Dictionary<string, object>>)parts[1];
        var member = item.ContainsKey("Member") ? Map(item["Member"]) : item;
        var text = new StringBuilder();
        foreach (string field in new[] { "Group", "Script", "Key", "Name", "Kind", "Flags", "Mask", "Unavailable", "NativeModelValid" })
            if (item.ContainsKey(field)) text.AppendLine(field + ": " + Value(item, field));
        foreach (string field in new[] { "Name", "Index", "Offset", "StoredLength", "Signature", "StoredSHA256", "DecodedSHA256" })
            if (member.ContainsKey(field)) text.AppendLine("Member " + field + ": " + Value(member, field));
        if (item.ContainsKey("PlacementKeys")) text.AppendLine("Placement keys: " + String.Join(", ", Array(item, "PlacementKeys").Select(x => Convert.ToString(x)).ToArray()));
        foreach (object value in Array(item, "Companions"))
        {
            var extra = Map(value);
            text.AppendLine("Companion: " + Value(extra, "Extension") + " flag=" + Value(extra, "Flag") + " slot=" + Value(extra, "Slot") +
                " stored=" + Value(extra, "Stored") + " hash=" + Value(extra, "DecodedSHA256"));
        }
        Dictionary<string, object> shared;
        if (index.TryGetValue(Value(member, "DecodedSHA256"), out shared))
            foreach (object value in Array(shared, "MapFiles"))
            {
                var occurrence = Map(value);
                text.AppendLine("Map file: " + Value(occurrence, "Area") + ".amdj > " + Value(occurrence, "MemberName") +
                    " (" + Value(occurrence, "Status") + (Value(occurrence, "Unavailable") == "True" ? ", unavailable" : "") + ")");
            }
        details.Text = text.ToString();
    }
    protected override void OnFormClosing(Forms.FormClosingEventArgs e)
    {
        generation++;
        if (pending != null) pending.Cancel();
        base.OnFormClosing(e);
    }
}

public sealed class DqixAreaBrowser : Forms.Form
{
    static readonly SemaphoreSlim conversionGate = new SemaphoreSlim(1, 1);
    readonly DqixModelOptions options;
    readonly string initialArea;
    readonly Forms.ComboBox areas = new Forms.ComboBox(), time = new Forms.ComboBox();
    readonly Forms.NumericUpDown sourceFrame = new Forms.NumericUpDown(), rate = new Forms.NumericUpDown();
    readonly Forms.Button open = new Forms.Button(), play = new Forms.Button(), cancel = new Forms.Button();
    readonly Forms.Button associations = new Forms.Button();
    readonly Forms.Label status = new Forms.Label();
    readonly Forms.TextBox details = new Forms.TextBox();
    readonly Forms.PictureBox surface = new Forms.PictureBox();
    readonly Forms.ListBox gallery = new Forms.ListBox();
    readonly Forms.TextBox search = new Forms.TextBox();
    readonly Forms.ComboBox resolution = new Forms.ComboBox();
    readonly Forms.Timer timer = new Forms.Timer();
    readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();
    readonly DqixAreaCamera camera = new DqixAreaCamera();
    readonly DqixModelRasterOptions raster = DqixAreaScenes.SceneRasterOptions(false);
    CancellationTokenSource pending;
    readonly object completionGate = new object();
    sealed class UiPost { public Action Apply, Discard; public bool Taken; }
    readonly List<UiPost> posts = new List<UiPost>();
    readonly Dictionary<string, DqixAreaScenes.Scene> resident = new Dictionary<string, DqixAreaScenes.Scene>(StringComparer.Ordinal);
    readonly List<string> recent = new List<string>();
    readonly Dictionary<string, string> residentKeys = new Dictionary<string, string>(StringComparer.Ordinal);
    readonly Dictionary<string, Bitmap> thumbnails = new Dictionary<string, Bitmap>(StringComparer.Ordinal);
    readonly Queue<string> thumbQueue = new Queue<string>();
    readonly HashSet<string> thumbRequested = new HashSet<string>(StringComparer.Ordinal);
    readonly HashSet<Forms.Keys> keys = new HashSet<Forms.Keys>();
    CancellationTokenSource thumbCancel, renderCancel;
    bool thumbBusy, renderBusy, renderDirty, looking;
    // Last factual scene-thumbnail failure (render or cache write). Thumbnails are optional
    // derivatives: their failure must not hide otherwise valid scene geometry. Retained for
    // diagnostics/status instead of being silently swallowed.
    volatile string thumbnailFailure;
    public string ThumbnailError { get { return thumbnailFailure; } }
    string desiredArea;
    List<string> allAreas = new List<string>();
    DqixAreaScenes.Scene scene;
    bool closing, changing, dragging, initialized, explicitSelection;
    int generation;
    double anchorFrame, playbackFrame;
    readonly System.Diagnostics.Stopwatch navigationClock = System.Diagnostics.Stopwatch.StartNew();
    System.Drawing.Point mouse;
    bool darkMode;
    public DqixAreaScenes.Scene CurrentScene { get { return scene; } }
    public string StatusText { get { return status.Text; } }
    public bool DarkMode
    {
        get { return darkMode; }
        set { if (darkMode == value) return; darkMode = value; DqixAreaTheme.For(darkMode).Apply(this); gallery.Invalidate(); }
    }
    public bool IsBusy { get { return pending != null; } }
    public bool IsPlaying { get { return clock.IsRunning; } }
    public long PlaybackFrame { get { return (long)playbackFrame; } }
    public DqixAreaCamera ViewCamera { get { return camera; } }
    public int ThumbnailCount { get { return thumbnails.Count; } }
    public DqixAreaBrowser(DqixModelOptions options) : this(options, null) { }
    public DqixAreaBrowser(DqixModelOptions options, string initialArea)
    {
        this.options = options; this.initialArea = initialArea; Name = "AreaBrowser"; Text = "DQIX Areas / scenes - inspection preview"; KeyPreview = true;
        Width = 1100; Height = 800; MinimumSize = new System.Drawing.Size(760, 550);
        var layout = new Forms.TableLayoutPanel { Dock = Forms.DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
        layout.RowStyles.Add(new Forms.RowStyle(Forms.SizeType.AutoSize));
        layout.RowStyles.Add(new Forms.RowStyle(Forms.SizeType.Percent, 100));
        layout.RowStyles.Add(new Forms.RowStyle(Forms.SizeType.AutoSize));
        layout.RowStyles.Add(new Forms.RowStyle(Forms.SizeType.Absolute, 140));
        var tools = new Forms.FlowLayoutPanel { Dock = Forms.DockStyle.Fill, AutoSize = true, WrapContents = true };
        areas.Name = "AreaName"; areas.Width = 130; areas.DropDownStyle = Forms.ComboBoxStyle.DropDownList;
        time.Name = "AreaTimeOfDay"; time.DropDownStyle = Forms.ComboBoxStyle.DropDownList; time.Width = 140;
        time.Items.AddRange(new object[] { "Time state 0", "Time state 1", "Time state 2", "Time state 3" }); time.SelectedIndex = 0;
        sourceFrame.Name = "AreaSourceFrame"; sourceFrame.Width = 80; sourceFrame.Maximum = 0;
        rate.Name = "AreaInspectionRate"; rate.Minimum = 1; rate.Maximum = 120; rate.Value = 30; rate.Width = 60;
        open.Name = "LoadArea"; open.Text = "Retry"; open.AutoSize = true;
        play.Name = "PlayAreaPatterns"; play.Text = "Play"; play.AutoSize = true; play.Enabled = false;
        cancel.Text = "Cancel"; cancel.Enabled = false;
        tools.Controls.AddRange(new Forms.Control[] { areas, open, cancel, time, play,
            new Forms.Label { Text = "Source frame", AutoSize = true, Padding = new Forms.Padding(0, 6, 0, 0) }, sourceFrame,
            new Forms.Label { Text = "Inspection frames/s", AutoSize = true, Padding = new Forms.Padding(0, 6, 0, 0) }, rate });
        var fit = new Forms.Button { Text = "Fit", AutoSize = true }; tools.Controls.Add(fit);
        var proof = new Forms.Button { Text = "Details", AutoSize = true }; tools.Controls.Add(proof);
        associations.Name = "AreaModelAssociations"; associations.Text = "Model associations"; associations.AutoSize = true; tools.Controls.Add(associations);
        resolution.Name = "AreaResolution"; resolution.DropDownStyle = Forms.ComboBoxStyle.DropDownList; resolution.Width = 125;
        resolution.Items.AddRange(new object[] { "Viewport (HD)", "1024 x 768", "512 x 384", "DS 256 x 192" }); resolution.SelectedIndex = 0; tools.Controls.Add(resolution);
        var exportPreview = new Forms.Button { Name = "ExportAreaPreview", Text = "Export preview...", AutoSize = true };
        exportPreview.Click += delegate
        {
            using (var dialog = new Forms.FolderBrowserDialog { Description = "Choose a destination for the preview export." })
                if (dialog.ShowDialog(this) == Forms.DialogResult.OK)
                    try { var r = ExportPreview(dialog.SelectedPath, new System.Collections.Generic.List<string>(), 0, 0); status.Text = "Preview exported: " + r.PngPath; }
                    catch (Exception error) { status.Text = "Preview export unavailable: " + error.Message; }
        };
        tools.Controls.Add(exportPreview);
        var exportAnimated = new Forms.Button { Name = "ExportAnimatedGif", Text = "Export animated GIF...", AutoSize = true };
        exportAnimated.Click += delegate
        {
            using (var dialog = new Forms.FolderBrowserDialog { Description = "Choose a destination for the animated export." })
                if (dialog.ShowDialog(this) == Forms.DialogResult.OK)
                    try { var r = ExportAnimatedPreview(dialog.SelectedPath, new System.Collections.Generic.List<string>(), 0, 0, (double)rate.Value); status.Text = "Animated exported: " + r.FilePath + " (" + r.FrameCount + " frames)"; }
                    catch (Exception error) { status.Text = "Animated export unavailable: " + error.Message; }
        };
        tools.Controls.Add(exportAnimated);
        tools.SetFlowBreak(resolution, true);
        tools.Controls.Add(new Forms.Label { Text = "WASD: fly  Q/E: down/up  Shift: faster  Hold right mouse: look  Esc: release  Left drag: orbit  Wheel: dolly", AutoSize = true });
        layout.Controls.Add(tools, 0, 0);
        surface.Dock = Forms.DockStyle.Fill; surface.BackColor = System.Drawing.Color.FromArgb(28, 32, 42); surface.SizeMode = Forms.PictureBoxSizeMode.Zoom;
        layout.Controls.Add(surface, 0, 1);
        status.AutoSize = true; status.MaximumSize = new System.Drawing.Size(1000, 0);
        status.Text = "Preview only. Native texture-pattern keys; other animations remain at rest. Timing is adjustable inspection timing.";
        layout.Controls.Add(status, 0, 2);
        details.Dock = Forms.DockStyle.Fill; details.Multiline = true; details.ReadOnly = true; details.ScrollBars = Forms.ScrollBars.Both; details.WordWrap = false;
        details.Visible = false; layout.RowStyles[3].Height = 0;
        layout.Controls.Add(details, 0, 3);
        var split = new Forms.SplitContainer { Dock = Forms.DockStyle.Fill, Width = 1000, SplitterDistance = 185 };
        var left = new Forms.Panel { Dock = Forms.DockStyle.Fill };
        search.Name = "AreaSearch"; search.Dock = Forms.DockStyle.Top;
        gallery.Name = "AreaThumbnails"; gallery.Dock = Forms.DockStyle.Fill; gallery.DrawMode = Forms.DrawMode.OwnerDrawFixed; gallery.ItemHeight = 118; gallery.IntegralHeight = false;
        left.Controls.Add(gallery); left.Controls.Add(search); split.Panel1.Controls.Add(left); split.Panel2.Controls.Add(layout); Controls.Add(split);
        gallery.DrawItem += DrawArea;
        gallery.SelectedIndexChanged += delegate { if (!changing && gallery.SelectedItem != null) areas.SelectedItem = gallery.SelectedItem; };
        search.TextChanged += delegate { FilterAreas(); };
        areas.SelectedIndexChanged += delegate
        {
            if (changing || areas.SelectedItem == null) return;
            changing = true; try { gallery.SelectedItem = areas.SelectedItem; } finally { changing = false; }
            LoadArea((string)areas.SelectedItem);
        };
        open.Click += delegate { if (areas.SelectedItem != null) LoadArea((string)areas.SelectedItem); };
        cancel.Click += delegate { if (pending != null) pending.Cancel(); };
        play.Click += delegate { SetPlaying(!clock.IsRunning); };
        time.SelectedIndexChanged += delegate { Render(); };
        sourceFrame.ValueChanged += delegate { if (!changing) { Pause(); playbackFrame = (double)sourceFrame.Value; Render(); } };
        rate.ValueChanged += delegate { bool playing = clock.IsRunning; FreezePlayback(); anchorFrame = playbackFrame; clock.Restart(); if (!playing) clock.Stop(); };
        resolution.SelectedIndexChanged += delegate { Render(); };
        fit.Click += delegate { Fit(); Render(); };
        proof.Click += delegate { details.Visible = !details.Visible; layout.RowStyles[3].Height = details.Visible ? 140 : 0; };
        associations.Click += delegate
        {
            var browser = new DqixAreaAssociationsForm(options.Workspace, DqixAreaAssociationReader.ManifestPath(options.Workspace, options.CodeDirectory), areas.SelectedItem as string);
            browser.DarkMode = DarkMode;
            browser.Show(this);
        };
        timer.Interval = 16; timer.Tick += delegate
        {
            double elapsed = Math.Min(.1, navigationClock.Elapsed.TotalSeconds); navigationClock.Restart();
            bool moved = keys.Count > 0 && scene != null;
            if (moved) camera.Move(Key(Forms.Keys.W) - Key(Forms.Keys.S), Key(Forms.Keys.D) - Key(Forms.Keys.A), Key(Forms.Keys.E) - Key(Forms.Keys.Q), elapsed,
                Math.Max(.1, camera.Radius * .35) * (keys.Contains(Forms.Keys.ShiftKey) ? 4 : 1));
            if (scene == null) return;
            long before = (long)playbackFrame;
            if (clock.IsRunning) playbackFrame = anchorFrame + clock.Elapsed.TotalSeconds * (double)rate.Value;
            changing = true; try { sourceFrame.Value = (decimal)((long)playbackFrame % Math.Max(1, scene.SourceFrames)); } finally { changing = false; }
            if (moved || before != (long)playbackFrame) Render();
        };
        surface.MouseDown += delegate(object sender, Forms.MouseEventArgs e) { surface.Focus(); if (e.Button == Forms.MouseButtons.Right) BeginLook(); else if (e.Button == Forms.MouseButtons.Left) { dragging = true; mouse = e.Location; surface.Capture = true; } };
        surface.MouseUp += delegate { ReleaseLook(); dragging = false; surface.Capture = false; };
        surface.MouseMove += delegate(object sender, Forms.MouseEventArgs e)
        {
            if (looking)
            {
                var center = new System.Drawing.Point(surface.Width / 2, surface.Height / 2); int dx = e.X - center.X, dy = e.Y - center.Y;
                if (dx == 0 && dy == 0) return; camera.Look(dx * .003, dy * .003); Forms.Cursor.Position = surface.PointToScreen(center); Render();
            }
            else if (dragging) { camera.Orbit((e.X - mouse.X) * .01, (e.Y - mouse.Y) * .01); mouse = e.Location; Render(); }
        };
        surface.MouseWheel += delegate(object sender, Forms.MouseEventArgs e) { camera.Move(e.Delta > 0 ? 1 : -1, 0, 0, .15, Math.Max(.1, camera.Radius)); Render(); };
        surface.Resize += delegate { Render(); };
        KeyDown += OnNavigationDown; KeyUp += delegate(object sender, Forms.KeyEventArgs e) { keys.Remove(e.KeyCode); };
        Deactivate += delegate { keys.Clear(); ReleaseLook(); dragging = false; };
        surface.MouseCaptureChanged += delegate { if (!surface.Capture) { ReleaseLook(); dragging = false; keys.Clear(); } };
        surface.Leave += delegate { keys.Clear(); ReleaseLook(); };
        Shown += delegate
        {
            try
            {
                InitializeAreas();
                if (areas.Items.Count > 0 && !explicitSelection) SelectArea(initialArea != null && areas.Items.Contains(initialArea) ? initialArea : areas.Items.Contains("F02") ? "F02" : (string)areas.Items[0]);
                else if (areas.SelectedItem != null && pending == null && scene == null) LoadArea((string)areas.SelectedItem);
            }
            catch (Exception error) { status.Text = "Area discovery unavailable: " + error.Message; }
        };
    }
    void InitializeAreas()
    {
        if (initialized) return;
        allAreas = DqixAreaScenes.Discover(options.Workspace);
        changing = true;
        try { areas.Items.AddRange(allAreas.Cast<object>().ToArray()); FilterAreas(); }
        finally { changing = false; }
        initialized = true; timer.Start();
    }
    public void SelectArea(string name)
    {
        if (closing) return;
        InitializeAreas();
        if (!areas.Items.Contains(name)) throw new InvalidDataException("Area does not have both original scene archives: " + name);
        explicitSelection = true;
        changing = true;
        try { areas.SelectedItem = name; gallery.SelectedItem = name; }
        finally { changing = false; }
        if (IsHandleCreated) LoadArea(name);
    }
    int Key(Forms.Keys key) { return keys.Contains(key) ? 1 : 0; }
    void OnNavigationDown(object sender, Forms.KeyEventArgs e)
    {
        if (e.KeyCode == Forms.Keys.Escape) { keys.Clear(); ReleaseLook(); e.Handled = true; return; }
        if ((!surface.Focused && !looking) || !new[] { Forms.Keys.W, Forms.Keys.A, Forms.Keys.S, Forms.Keys.D, Forms.Keys.Q, Forms.Keys.E, Forms.Keys.ShiftKey }.Contains(e.KeyCode)) return;
        keys.Add(e.KeyCode); e.Handled = true; e.SuppressKeyPress = true;
    }
    void BeginLook()
    {
        if (looking) return; looking = true; surface.Capture = true; mouse = Forms.Cursor.Position; Forms.Cursor.Hide();
        Forms.Cursor.Position = surface.PointToScreen(new System.Drawing.Point(surface.Width / 2, surface.Height / 2));
    }
    void ReleaseLook()
    {
        if (!looking) return; looking = false; Forms.Cursor.Show(); Forms.Cursor.Position = mouse; surface.Capture = false;
    }
    void FreezePlayback() { if (clock.IsRunning) playbackFrame = anchorFrame + clock.Elapsed.TotalSeconds * (double)rate.Value; }
    void Pause() { FreezePlayback(); clock.Stop(); play.Text = "Play"; }
    public void SetPlaying(bool value)
    {
        if (!value) { Pause(); return; }
        if (scene == null || scene.SourceFrames <= 1 || clock.IsRunning) return;
        anchorFrame = playbackFrame; clock.Restart(); play.Text = "Pause";
    }
    void Post(Action apply, Action discard)
    {
        var post = new UiPost { Apply = apply, Discard = discard };
        lock (completionGate) { if (closing) { discard(); return; } posts.Add(post); }
        try
        {
            BeginInvoke(new Action(delegate
            {
                lock (completionGate) { if (post.Taken) return; post.Taken = true; posts.Remove(post); }
                if (closing) post.Discard(); else post.Apply();
            }));
        }
        catch (InvalidOperationException)
        { lock (completionGate) { if (!post.Taken) { post.Taken = true; posts.Remove(post); post.Discard(); } } }
    }
    void FilterAreas()
    {
        string selected = areas.SelectedItem as string; changing = true;
        try
        {
            gallery.BeginUpdate(); gallery.Items.Clear();
            gallery.Items.AddRange(allAreas.Where(a => a.IndexOf(search.Text, StringComparison.OrdinalIgnoreCase) >= 0).Cast<object>().ToArray());
            gallery.SelectedItem = selected;
        }
        finally { gallery.EndUpdate(); changing = false; }
    }
    void DrawArea(object sender, Forms.DrawItemEventArgs e)
    {
        // Dispose() sets closing before it releases thumbnail images, so a queued paint must not
        // draw a disposed bitmap (GDI+ reports that as a generic ExternalException).
        if (closing || e.Index < 0 || e.Index >= gallery.Items.Count) return;
        var theme = DqixAreaTheme.For(DarkMode);
        bool selected = (e.State & Forms.DrawItemState.Selected) == Forms.DrawItemState.Selected;
        if (theme.IsDark)
        {
            using (var brush = new SolidBrush(selected ? theme.SelectionBack : theme.Field)) e.Graphics.FillRectangle(brush, e.Bounds);
        }
        else e.DrawBackground();
        string area = (string)gallery.Items[e.Index]; Bitmap bitmap;
        var rect = new System.Drawing.Rectangle(e.Bounds.X + 4, e.Bounds.Y + 3, Math.Min(144, e.Bounds.Width - 8), 94);
        if (thumbnails.TryGetValue(area, out bitmap)) e.Graphics.DrawImage(bitmap, rect);
        else
        {
            using (var brush = new SolidBrush(System.Drawing.Color.FromArgb(36, 40, 48))) e.Graphics.FillRectangle(brush, rect);
            Forms.TextRenderer.DrawText(e.Graphics, "Preview pending", Font, rect, System.Drawing.Color.Silver, Forms.TextFormatFlags.HorizontalCenter | Forms.TextFormatFlags.VerticalCenter);
            RequestThumbnail(area);
        }
        var textColor = theme.IsDark ? (selected ? theme.SelectionText : theme.Text) : e.ForeColor;
        Forms.TextRenderer.DrawText(e.Graphics, area, Font, new System.Drawing.Point(e.Bounds.X + 6, e.Bounds.Y + 97), textColor); e.DrawFocusRectangle();
    }
    string Fingerprint(string area)
    {
        string map = DqixAreaScenes.MapFolder(options.Workspace);
        string recipe = "area-thumb-hd-2\n" + area + "\n" + String.Join("\n", options.HelperHashes.OrderBy(h => h.Key).Select(h => h.Key + h.Value)) + "\n" +
            DqixModelResources.Hash(DqixAreaScenes.ResolveAmblPath(map, area, CancellationToken.None), CancellationToken.None) + "\n" + DqixModelResources.Hash(DqixModelResources.LocalPath(map, area + ".amdj"), CancellationToken.None);
        return DqixAssetContainers.Hash(Encoding.UTF8.GetBytes(recipe));
    }
    string ThumbnailPath(string key)
    {
        string cache = DqixModelResources.LocalPath(options.Workspace, options.CacheDirectory);
        string directory = DqixModelResources.LocalPath(cache, "scene-thumbnails"); System.IO.Directory.CreateDirectory(directory);
        return DqixModelResources.LocalPath(directory, key + ".png");
    }
    // GDI+ reports "A generic error occurred in GDI+." for an Image.Save path that exceeds the
    // legacy MAX_PATH budget, so a long prepared-workspace cache path must be diagnosed before
    // Save. The cache is optional: callers keep the rendered thumbnail and report this failure.
    internal const int LegacyPathLimit = 260;
    internal static string DescribeThumbnailFailure(string stage, string path, Exception error)
    {
        Exception root = error; while (root.InnerException != null) root = root.InnerException;
        string where = String.IsNullOrEmpty(path) ? "" : " at " + path + " (" + path.Length + " chars" +
            (path.Length >= LegacyPathLimit ? "; legacy MAX_PATH limit is " + LegacyPathLimit : "") + ")";
        return stage + where + ": " + root.GetType().Name + ": " + root.Message;
    }
    internal static void WriteThumbnailCache(Bitmap bitmap, string path, CancellationToken token)
    {
        if (bitmap == null) throw new ArgumentNullException("bitmap");
        if (String.IsNullOrEmpty(path)) throw new ArgumentException("Scene thumbnail path is required.", "path");
        // Keep the temporary name short and inside the same directory. The previous
        // "<64-char key>.png.<32-char guid>.tmp" name pushed prepared-workspace cache paths past
        // MAX_PATH, and GDI+ surfaced that as a generic ExternalException.
        string directory = System.IO.Path.GetDirectoryName(path);
        string temp = System.IO.Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
        string sha = path + ".sha256";
        if (temp.Length >= LegacyPathLimit || sha.Length >= LegacyPathLimit)
            throw new IOException("Scene thumbnail cache path is at or beyond the legacy MAX_PATH limit (" +
                LegacyPathLimit + " chars): cache " + path.Length + " chars, temporary " + temp.Length +
                " chars, hash " + sha.Length + " chars. " + path);
        try
        {
            bitmap.Save(temp, ImageFormat.Png); DqixViewerStartup.NoLinks(path); DqixViewerStartup.NoLinks(sha);
            if (File.Exists(path)) File.Delete(path); File.Move(temp, path); File.WriteAllText(sha, DqixModelResources.Hash(path, token));
        }
        catch (Exception error)
        {
            throw new IOException(DescribeThumbnailFailure("Scene thumbnail cache write failed", temp, error), error);
        }
        finally { if (File.Exists(temp)) { try { File.Delete(temp); } catch (IOException) { } } }
    }
    Bitmap ReadThumbnail(string key)
    {
        string path = ThumbnailPath(key);
        try
        {
            DqixViewerStartup.NoLinks(path); DqixViewerStartup.NoLinks(path + ".sha256");
            if (!File.Exists(path) || !File.Exists(path + ".sha256") || new FileInfo(path).Length > 1048576 || new FileInfo(path + ".sha256").Length > 128) return null;
            if (DqixModelResources.Hash(path, CancellationToken.None) != File.ReadAllText(path + ".sha256")) return null;
            using (var b = new Bitmap(path)) { if (b.Width != 144 || b.Height != 96) return null; return new Bitmap(b); }
        }
        catch (System.Runtime.InteropServices.ExternalException error) { thumbnailFailure = DescribeThumbnailFailure("Scene thumbnail cache read failed", path, error); return null; }
        catch (IOException) { return null; } catch (ArgumentException) { return null; }
    }
    Bitmap MakeThumbnail(DqixAreaScenes.Scene source, string key, CancellationToken token, out string cacheFailure)
    {
        var c = new DqixAreaCamera(); c.Fit(source.Bounds, 1.5);
        cacheFailure = null;
        using (var image = RenderScene(source, c.Snapshot(), 144, 96, 0, 0, token))
        {
            var bitmap = new Bitmap(image);
            string cachePath = ThumbnailPath(key);
            try { WriteThumbnailCache(bitmap, cachePath, token); return bitmap; }
            catch (Exception error) { cacheFailure = DescribeThumbnailFailure("Scene thumbnail cache failed", cachePath, error); return bitmap; }
        }
    }
    void StoreThumbnail(string area, Bitmap bitmap)
    {
        if (bitmap == null) return; Bitmap old;
        if (thumbnails.TryGetValue(area, out old)) old.Dispose(); thumbnails[area] = bitmap;
        int itemIndex = gallery.Items.IndexOf(area);
        if (itemIndex >= 0) gallery.Invalidate(gallery.GetItemRectangle(itemIndex));
        else gallery.Invalidate();
    }
    void RequestThumbnail(string area)
    {
        if (closing || !thumbRequested.Add(area)) return; thumbQueue.Enqueue(area); StartNextThumbnail();
    }
    void StartNextThumbnail()
    {
        if (closing || thumbBusy || pending != null || thumbQueue.Count == 0) return;
        string area = thumbQueue.Dequeue(); if (thumbnails.ContainsKey(area)) { StartNextThumbnail(); return; }
        thumbBusy = true; var cts = new CancellationTokenSource(); thumbCancel = cts;
        System.Threading.Tasks.Task.Factory.StartNew(delegate
        {
            Bitmap bitmap = null; DqixAreaScenes.Scene temporary = null; bool held = false, cancelled = false;
            try
            {
                string key = Fingerprint(area); bitmap = ReadThumbnail(key);
                if (bitmap == null)
                {
                    conversionGate.Wait(cts.Token); held = true;
                    temporary = DqixAreaScenes.Load(options, area, cts.Token, null);
                    string cacheFailure = null; bitmap = MakeThumbnail(temporary, key, cts.Token, out cacheFailure);
                    if (cacheFailure != null) thumbnailFailure = cacheFailure;
                }
            }
            catch (OperationCanceledException) { cancelled = true; }
            catch (Exception error) { thumbnailFailure = DescribeThumbnailFailure("Scene thumbnail failed for " + area, null, error); }
            finally { if (temporary != null) temporary.Dispose(); if (held) conversionGate.Release(); }
            var result = bitmap;
            Post(delegate
            {
                thumbBusy = false; thumbCancel = null; cts.Dispose();
                if (cancelled) thumbRequested.Remove(area); StoreThumbnail(area, result); StartNextThumbnail();
            }, delegate { if (result != null) result.Dispose(); cts.Dispose(); });
        });
    }
    public void LoadArea(string name)
    {
        if (closing) return;
        if (scene != null && scene.Area == name && pending == null) return;
        if (pending != null && desiredArea == name) return;
        desiredArea = name;
        if (pending != null) { pending.Cancel(); return; }
        if (thumbCancel != null) thumbCancel.Cancel();
        Pause(); keys.Clear(); ReleaseLook(); scene = null; playbackFrame = 0; generation++;
        if (renderCancel != null) renderCancel.Cancel();
        ReplaceImage(null); details.Clear(); play.Enabled = false;
        try
        {
            DqixAreaScenes.Scene cached;
            if (resident.TryGetValue(name, out cached) && residentKeys[name] == Fingerprint(name)) { Present(cached); return; }
        }
        catch (Exception error) { status.Text = "Area unavailable: " + error.Message; return; }
        var source = new CancellationTokenSource(); pending = source;
        open.Enabled = false; cancel.Enabled = true; status.Text = "Loading " + name + " automatically from original area archives...";
        System.Threading.Tasks.Task.Factory.StartNew(delegate
        {
            DqixAreaScenes.Scene ready = null; Bitmap thumbnail = null; Exception failure = null; string key = null; bool held = false;
            string thumbnailFailureText = null;
            try
            {
                conversionGate.Wait(source.Token); held = true;
                key = Fingerprint(name);
                ready = DqixAreaScenes.Load(options, name, source.Token, null);
                try { thumbnail = MakeThumbnail(ready, key, source.Token, out thumbnailFailureText); }
                catch (OperationCanceledException) { throw; }
                catch (Exception error) { thumbnailFailureText = DescribeThumbnailFailure("Scene thumbnail failed for " + name, null, error); }
                source.Token.ThrowIfCancellationRequested();
            }
            catch (Exception error) { failure = error; }
            finally { if (held) conversionGate.Release(); }
            Post(delegate
            {
                bool cancelled = source.IsCancellationRequested; pending = null; source.Dispose(); open.Enabled = true; cancel.Enabled = false;
                if (cancelled || desiredArea != name || failure != null)
                {
                    if (ready != null) ready.Dispose(); if (thumbnail != null) thumbnail.Dispose();
                    if (desiredArea != name) LoadArea(desiredArea);
                    else { status.Text = cancelled ? "Area load cancelled; choose another area or Retry." : "Area preview unavailable: " + failure.Message; StartNextThumbnail(); }
                    return;
                }
                // A scene-thumbnail failure is diagnostic only; it must not discard valid geometry.
                if (thumbnailFailureText != null) thumbnailFailure = thumbnailFailureText;
                DqixAreaScenes.Scene old; if (resident.TryGetValue(name, out old)) Retire(old);
                resident[name] = ready; residentKeys[name] = key; StoreThumbnail(name, thumbnail); Present(ready, thumbnailFailureText);
            }, delegate { if (ready != null) ready.Dispose(); if (thumbnail != null) thumbnail.Dispose(); source.Dispose(); });
        });
    }
    static void Retire(DqixAreaScenes.Scene old) { System.Threading.Tasks.Task.Factory.StartNew(delegate { old.Dispose(); }); }
    void Present(DqixAreaScenes.Scene ready, string thumbnailFailureText = null)
    {
        scene = ready; recent.Remove(ready.Area); recent.Add(ready.Area);
        while (recent.Count > 3) { string victim = recent[0]; recent.RemoveAt(0); Retire(resident[victim]); resident.Remove(victim); residentKeys.Remove(victim); }
        changing = true; try { sourceFrame.Maximum = Math.Max(0, scene.SourceFrames - 1); sourceFrame.Value = 0; } finally { changing = false; }
        playbackFrame = 0; play.Enabled = scene.SourceFrames > 1; open.Enabled = true; cancel.Enabled = false;
        details.Text = scene.Evidence;
        status.Text = scene.Area + ": " + scene.Instances + " instances; " + scene.PatternTracks + " pattern, " + scene.UVTracks + " UV, " + scene.ColorTracks + " material tracks. " +
            scene.MissingResources + " unavailable models; " + scene.OmittedPlacements + " omitted placements. Inspection playback; see Details for limitations.";
        if (thumbnailFailureText != null) status.Text += " Thumbnail unavailable: " + thumbnailFailureText;
        Fit(); Render(); StartNextThumbnail();
    }
    void Fit()
    {
        if (scene == null) return; camera.Fit(scene.Bounds, Math.Max(.1, surface.Width / (double)Math.Max(1, surface.Height)));
    }
    public Bitmap CaptureFrame(int timeOfDay, int frame)
    {
        if (scene == null) throw new InvalidOperationException("No area loaded.");
        return RenderScene(scene, camera.Snapshot(), 1024, 768, timeOfDay, frame, CancellationToken.None);
    }

    // M3: render the current area/scene preview (PNG) to a user destination.
    public DqixPreviewExport.StillResult ExportPreview(string parent, IEnumerable<string> protectedRoots, int width, int height)
    {
        if (scene == null) throw new InvalidOperationException("No area loaded.");
        int w = width > 0 ? width : 1024;
        int h = height > 0 ? height : 768;
        if (w <= 0 || h <= 0) throw new ArgumentException("Invalid dimensions.");
        int timeState = Math.Max(0, time.SelectedIndex);
        long frame = (long)playbackFrame;
        var roots = new List<string>();
        if (protectedRoots != null) roots.AddRange(protectedRoots);
        var recipe = new DqixPreviewExport.StillRecipe
        {
            Section = "Areas",
            Identity = scene.Area,
            Label = scene.Area,
            CaptureMode = "visible-view",
            Width = w,
            Height = h,
            SizeMode = "current-preview",
            BackgroundArgb = unchecked((int)((uint)0xFF000000 | (uint)((raster.BackgroundR & 0xFF) << 16) | (uint)((raster.BackgroundG & 0xFF) << 8) | (uint)(raster.BackgroundB & 0xFF))),
            PreserveAlpha = true,
            TimingProfileVersion = "inspect-v1",
            SamplingMode = "static",
        };
        recipe.SourceHashes["area"] = scene.Area;
        recipe.Limitations.Add("Derived render: inspection preview, not native export.");
        return DqixPreviewExport.ExportStill(recipe, delegate
        {
            var view = camera.Snapshot();
            List<DqixModelPart> parts;
            lock (scene) { parts = scene.EvaluateAt(timeState, frame); }
            var target = new DqixModelFrame(w, h); // transparent background for preview content
            DqixModelRasterizer.Render(target, view, parts, scene.Texture, raster, CancellationToken.None);
            return DqixModelWindowsGeometry.ToBitmap(target);
        }, parent, roots);
    }

    // M4: export an animated GIF of the current area/scene playback.
    public DqixAnimatedExport.AnimatedResult ExportAnimatedPreview(string parent, IEnumerable<string> protectedRoots, int width, int height, double fps)
    {
        if (scene == null) throw new InvalidOperationException("No area loaded.");
        if (fps <= 0) fps = 30;
        int w = width > 0 ? width : 1024;
        int h = height > 0 ? height : 768;
        if (w <= 0 || h <= 0) throw new ArgumentException("Invalid dimensions.");
        int timeState = Math.Max(0, time.SelectedIndex);
        int frames = scene.SourceFrames;
        if (frames < 2) frames = 2;
        if (frames > 360) frames = 360;
        var roots = new List<string>();
        if (protectedRoots != null) roots.AddRange(protectedRoots);
        var recipe = new DqixAnimatedExport.AnimatedRecipe
        {
            Section = "Areas",
            Identity = scene.Area,
            Label = scene.Area,
            Width = w,
            Height = h,
            FramesPerSecond = fps,
            FrameCount = frames,
            SamplingMode = "smooth",
            TimingProfileVersion = "inspect-v1",
        };
        recipe.SourceHashes["area"] = scene.Area;
        recipe.Limitations.Add("Derived render: inspection playback; not native export.");
        return DqixAnimatedExport.ExportGif(recipe, delegate(int i)
        {
            long frame = i % Math.Max(1, scene.SourceFrames);
            var view = camera.Snapshot();
            List<DqixModelPart> parts;
            lock (scene) { parts = scene.EvaluateAt(timeState, frame); }
            var target = new DqixModelFrame(w, h); // transparent background for preview content
            DqixModelRasterizer.Render(target, view, parts, scene.Texture, raster, CancellationToken.None);
            return DqixModelWindowsGeometry.ToBitmap(target);
        }, parent, roots);
    }

    // Aliases for callers/tests using alternate naming.
    public DqixPreviewExport.StillResult ExportAreaPreview(string parent, IEnumerable<string> protectedRoots, int width, int height) { return ExportPreview(parent, protectedRoots, width, height); }
    public DqixPreviewExport.StillResult ExportScenePreview(string parent, IEnumerable<string> protectedRoots, int width, int height) { return ExportPreview(parent, protectedRoots, width, height); }
    public DqixPreviewExport.StillResult ExportAreaScenePreview(string parent, IEnumerable<string> protectedRoots, int width, int height) { return ExportPreview(parent, protectedRoots, width, height); }
    public DqixAnimatedExport.AnimatedResult ExportAnimatedGif(string parent, IEnumerable<string> protectedRoots, int width, int height, double fps) { return ExportAnimatedPreview(parent, protectedRoots, width, height, fps); }
    public DqixAnimatedExport.AnimatedResult ExportAreaAnimatedPreview(string parent, IEnumerable<string> protectedRoots, int width, int height, double fps) { return ExportAnimatedPreview(parent, protectedRoots, width, height, fps); }
    public DqixAnimatedExport.AnimatedResult ExportAreaAnimatedGif(string parent, IEnumerable<string> protectedRoots, int width, int height, double fps) { return ExportAnimatedPreview(parent, protectedRoots, width, height, fps); }
    public DqixAnimatedExport.AnimatedResult ExportSceneAnimatedPreview(string parent, IEnumerable<string> protectedRoots, int width, int height, double fps) { return ExportAnimatedPreview(parent, protectedRoots, width, height, fps); }
    static Bitmap RenderScene(DqixAreaScenes.Scene source, DqixModelCamera view, int width, int height, int timeState, long frame, CancellationToken token)
    {
        lock (source)
        {
            var raster = DqixAreaScenes.SceneRasterOptions(false);
            var image = new DqixModelFrame(width, height, raster.BackgroundR, raster.BackgroundG, raster.BackgroundB);
            DqixModelRasterizer.Render(image, view, source.EvaluateAt(timeState, frame), source.Texture, raster, token); return DqixModelWindowsGeometry.ToBitmap(image);
        }
    }
    public System.Drawing.Size RenderSize
    {
        get
        {
            if (resolution.SelectedIndex == 3) return new System.Drawing.Size(256, 192);
            if (resolution.SelectedIndex == 2) return new System.Drawing.Size(512, 384);
            if (resolution.SelectedIndex == 1) return new System.Drawing.Size(1024, 768);
            double scale = Math.Min(1, Math.Min(1280.0 / Math.Max(1, surface.Width), 960.0 / Math.Max(1, surface.Height)));
            return new System.Drawing.Size(Math.Max(64, (int)(surface.Width * scale)), Math.Max(64, (int)(surface.Height * scale)));
        }
    }
    void Render()
    {
        if (scene == null || closing || surface.Width < 1 || surface.Height < 1) return;
        if (renderBusy) { renderDirty = true; return; }
        renderDirty = false; renderBusy = true;
        var current = scene; var view = camera.Snapshot(); var size = RenderSize; int timeState = Math.Max(0, time.SelectedIndex); long at = (long)playbackFrame; int request = generation;
        var cts = new CancellationTokenSource(); renderCancel = cts;
        System.Threading.Tasks.Task.Factory.StartNew(delegate
        {
            Bitmap bitmap = null; string error = null;
            try { bitmap = RenderScene(current, view, size.Width, size.Height, timeState, at, cts.Token); }
            catch (OperationCanceledException) { }
            catch (Exception failure) { error = failure.Message; }
            Post(delegate
            {
                renderBusy = false; renderCancel = null; cts.Dispose();
                if (request == generation && current == scene) { if (bitmap != null) ReplaceImage(bitmap); if (error != null) { Pause(); status.Text = "Area render unavailable: " + error; } }
                else if (bitmap != null) bitmap.Dispose();
                if (renderDirty || request != generation) Render();
            }, delegate { if (bitmap != null) bitmap.Dispose(); cts.Dispose(); });
        });
    }
    void ReplaceImage(Bitmap bitmap) { var old = surface.Image; surface.Image = bitmap; if (old != null) old.Dispose(); }
    protected override void Dispose(bool disposing)
    {
        if (disposing && !closing)
        {
            closing = true; generation++; Pause(); timer.Dispose(); keys.Clear(); ReleaseLook();
            lock (completionGate)
            {
                if (pending != null) pending.Cancel();
                if (thumbCancel != null) thumbCancel.Cancel(); if (renderCancel != null) renderCancel.Cancel();
                foreach (var post in posts) { if (!post.Taken) { post.Taken = true; post.Discard(); } } posts.Clear();
            }
            foreach (var s in resident.Values) Retire(s); resident.Clear(); scene = null; ReplaceImage(null);
            foreach (var image in thumbnails.Values) image.Dispose(); thumbnails.Clear();
        }
        base.Dispose(disposing);
    }
}
// Map section view: pick a map id from data/data/map, decode its scene with DqixAreaScenes (NARC ->
// LZ10 -> BMD0/BTX0), draw it with DqixModelRasterizer on a worker thread, and export the drawn
// image through DqixPreviewExport. Placements are shown only when a decoded position exists: the
// .bmbl bytes are a script (scene group and texture-bank opcodes), not a position table, so this
// view reports zero markers instead of plotting bytes it has not decoded.
// The Maps 3D collision layer's wireframe control. It draws the triangles DqixCollision proves for
// one selected .col2 member; it is a plain Control so a headless run can render it to a bitmap.
sealed class DqixMapCollisionLayerView : Forms.Control
{
    DqixCollision collision;
    int highlightRow = -1, highlightColumn = -1;

    public DqixMapCollisionLayerView()
    {
        Name = "MapCollisionView";
        BackColor = Color.FromArgb(24, 26, 32);
        DoubleBuffered = true;
        ShowCollision = true;
    }

    public bool ShowCollision { get; set; }
    public DqixCollision Collision
    {
        get { return collision; }
        set { collision = value; Invalidate(); }
    }
    public int HighlightRow { get { return highlightRow; } }
    public int HighlightColumn { get { return highlightColumn; } }
    public void HighlightCell(int row, int column)
    {
        if (row == highlightRow && column == highlightColumn) return;
        highlightRow = row; highlightColumn = column;
        Invalidate();
    }
    public void ClearHighlight() { HighlightCell(-1, -1); }
    public string StatusText()
    {
        if (collision == null) return "Collision: no area loaded.";
        if (!ShowCollision) return "Collision: hidden. " + collision.Summary();
        string text = collision.Summary();
        DqixCollisionCell cell = collision.CellAt(highlightRow, highlightColumn);
        if (cell != null) text += " Cell " + cell.Row + "," + cell.Column + ": " + cell.Count + " triangle(s).";
        return text;
    }
    public Bitmap RenderToBitmap() { return RenderToBitmap(Math.Max(1, Width), Math.Max(1, Height)); }
    public Bitmap RenderToBitmap(int width, int height)
    {
        width = Math.Max(1, width); height = Math.Max(1, height);
        Bitmap bitmap = new Bitmap(width, height);
        using (Graphics graphics = Graphics.FromImage(bitmap)) Draw(graphics, width, height);
        return bitmap;
    }
    protected override void OnPaint(Forms.PaintEventArgs e)
    {
        base.OnPaint(e);
        Draw(e.Graphics, Width, Height);
    }
    void Draw(Graphics graphics, int width, int height)
    {
        graphics.Clear(BackColor);
        if (collision == null || !ShowCollision || collision.Triangles.Count == 0) return;
        float minX = Single.MaxValue, minY = Single.MaxValue, minZ = Single.MaxValue;
        float maxX = Single.MinValue, maxY = Single.MinValue, maxZ = Single.MinValue;
        foreach (DqixCollisionTriangle triangle in collision.Triangles)
            for (int v = 0; v < 3; v++)
            {
                float x = triangle.World[v * 3], y = triangle.World[v * 3 + 1], z = triangle.World[v * 3 + 2];
                if (x < minX) minX = x; if (x > maxX) maxX = x;
                if (y < minY) minY = y; if (y > maxY) maxY = y;
                if (z < minZ) minZ = z; if (z > maxZ) maxZ = z;
            }
        float cos = 0.8660254f, sin = 0.5f;
        float spanX = (maxX - minX) * cos + (maxZ - minZ) * cos;
        float spanY = (maxX - minX) * sin + (maxZ - minZ) * sin + (maxY - minY);
        float scale = Math.Min((width - 16f) / Math.Max(1f, spanX), (height - 16f) / Math.Max(1f, spanY));
        if (scale <= 0 || Single.IsInfinity(scale)) scale = 1f;
        float offsetX = width / 2f - ((minX - minZ) * cos) * scale;
        float offsetY = height / 2f + ((minX + minZ) * sin - (minY + maxY) / 2f) * scale;
        PointF[] points = new PointF[3];
        using (Pen edge = new Pen(Color.FromArgb(120, 200, 255), 1f))
        using (Pen hot = new Pen(Color.FromArgb(255, 170, 60), 2f))
        {
            DqixCollisionCell cell = collision.CellAt(highlightRow, highlightColumn);
            HashSet<int> marked = new HashSet<int>();
            if (cell != null) foreach (int index in cell.Triangles) marked.Add(index);
            foreach (DqixCollisionTriangle triangle in collision.Triangles)
            {
                for (int v = 0; v < 3; v++)
                {
                    float x = triangle.World[v * 3], y = triangle.World[v * 3 + 1], z = triangle.World[v * 3 + 2];
                    points[v] = new PointF(offsetX + (x - z) * cos * scale, offsetY - ((x + z) * sin - y) * scale);
                }
                graphics.DrawPolygon(marked.Contains(triangle.Index) ? hot : edge, points);
            }
        }
    }
}

public sealed class DqixMapViewPanel : Forms.UserControl
{
    readonly DqixModelOptions options;
    readonly string mapRoot;
    readonly Forms.ComboBox picker = new Forms.ComboBox();
    readonly List<string> allMapIds = new List<string>();
    bool changingPicker;
    readonly Forms.CheckBox autoSelectMap = new Forms.CheckBox { Text = "Auto-select 3D map", AutoSize = true, Name = "AutoSelect3DMap",
        AccessibleName = "Auto-select 3D map", AccessibleDescription = "When on, choosing a 2D map preview also selects its matching 3D map area preview. Display-only; remembered with the other view options." };
    readonly Forms.PictureBox canvas = new Forms.PictureBox();
    readonly Forms.Panel viewHost = new Forms.Panel { Dock = Forms.DockStyle.Fill };
    readonly DqixMapCollisionLayerView collisionView = new DqixMapCollisionLayerView { Dock = Forms.DockStyle.Fill, Visible = false };
    readonly Forms.Label status = new Forms.Label();
    readonly Forms.Button exportButton = new Forms.Button();
    readonly Forms.Button geometryButton = new Forms.Button();
    readonly Forms.Button sceneButton = new Forms.Button();
    readonly Forms.ComboBox time = new Forms.ComboBox();
    readonly Forms.TreeView objects = new Forms.TreeView();
    readonly Forms.FlowLayoutPanel versionPanel = new Forms.FlowLayoutPanel { FlowDirection = Forms.FlowDirection.TopDown, WrapContents = false, AutoSize = false, Dock = Forms.DockStyle.Bottom, Visible = false, Padding = new Forms.Padding(4, 2, 4, 4), Name = "MapTextureVersionPanel", AccessibleName = "Texture version selector" };
    readonly Forms.Label versionTitle = new Forms.Label { AutoSize = true, Name = "MapTextureVersionTitle", Text = "Texture version", MaximumSize = new System.Drawing.Size(280, 0) };
    readonly Forms.FlowLayoutPanel versionList = new Forms.FlowLayoutPanel { FlowDirection = Forms.FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = Forms.AutoSizeMode.GrowAndShrink, Name = "MapTextureVersionOptions", AccessibleName = "Texture versions" };
    readonly List<Forms.PictureBox> versionPreviewBoxes = new List<Forms.PictureBox>();
    readonly List<Forms.RadioButton> versionRadios = new List<Forms.RadioButton>();
    readonly Dictionary<string, Dictionary<string, string>> textureChoicesByArea = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
    bool changingVersion;
    readonly CancellationTokenSource exportCancel = new CancellationTokenSource();
    bool exportRunning;
    public bool ExportInProgress { get { return exportRunning; } }
    readonly Forms.Button fitButton = new Forms.Button();
    readonly Forms.Button focusButton = new Forms.Button();
    readonly Forms.SplitContainer body = new Forms.SplitContainer();
    readonly Forms.Timer settle = new Forms.Timer();
    readonly DqixModelCamera camera = new DqixModelCamera();
    readonly Dictionary<string, DqixAreaScenes.Scene> resident = new Dictionary<string, DqixAreaScenes.Scene>(StringComparer.Ordinal);
    readonly List<string> recent = new List<string>();
    readonly Dictionary<string, string> residentKeys = new Dictionary<string, string>(StringComparer.Ordinal);
    readonly Dictionary<long, Forms.TreeNode> placementNodes = new Dictionary<long, Forms.TreeNode>();
    readonly Dictionary<DqixAreaScenes.MissingComponent, Forms.TreeNode> missingNodes = new Dictionary<DqixAreaScenes.MissingComponent, Forms.TreeNode>();
    // The collision layer is part of the Maps panel: a visible, labelled switch. The .col2 OBJ export
    // honours it, so an ordinary user reaches collision without a developer switch.
    readonly Forms.CheckBox collisionLayer = new Forms.CheckBox { Text = "Collision layer (.col2)", AutoSize = true, Checked = true, Name = "CollisionLayer", AccessibleName = "Include the area's .col2 collision surface in the geometry export" };
    CancellationTokenSource cancel, renderCancel;
    int generation, renderGeneration;
    bool changingTime, changingTreeSelection, orbiting, panning, interacting;
    System.Drawing.Point dragAt;
    Bitmap image;
    string area;
    string lastError, statusBase, renderSummary;
    string renderBackendStatus = "";
    readonly object gpuRenderGate = new object();
    DqixGpuViewport gpuViewport;
    readonly DqixModelMesh gpuMesh = new DqixModelMesh { ModelName = "map-scene-preview" };
    DqixAreaScenes.Scene scene;
    public int PartCount, TriangleCount, MarkerCount;
    public long LoadMilliseconds;
    public int MissingCount;
    public int SceneLoadCount { get; private set; }
    public int RenderCount { get; private set; }
    public double LastRenderFrameMilliseconds { get; private set; }
    public double LastSceneEvaluationMilliseconds { get; private set; }
    public double LastBitmapConversionMilliseconds { get; private set; }
    public double LastUiDispatchMilliseconds { get; private set; }
    public string LastRenderBackendStatus { get { return renderBackendStatus; } }
    public string LastLoadSource { get; private set; }
    public DqixAreaScenes.PlacementInfo SelectedPlacement { get; private set; }
    public DqixAreaScenes.MissingComponent SelectedMissing { get; private set; }
    public Forms.TreeView ObjectTree { get { return objects; } }
    /// <summary>True when the current scene has real differing carriers and shows the contextual selector.</summary>
    public bool HasTextureVersionSelector { get { return scene != null && scene.TextureVersionOptions.Count > 0; } }
    public bool TextureVersionSelectorVisible { get { return versionPanel.Visible; } }
    public int TextureVersionCount { get { return scene == null ? 0 : scene.TextureVersionOptions.Count; } }
    public DqixAreaScenes.TextureVersionOption[] TextureVersionChoices
    {
        get { return scene == null ? new DqixAreaScenes.TextureVersionOption[0] : scene.TextureVersionOptions.ToArray(); }
    }
    public string SelectedTextureVersion(string texture)
    {
        if (scene == null || String.IsNullOrEmpty(texture)) return null;
        string chosen;
        Dictionary<string, string> map;
        if (textureChoicesByArea.TryGetValue(area, out map) && map.TryGetValue(texture, out chosen)) return chosen;
        if (scene.TextureVersionSelection.TryGetValue(texture, out chosen)) return chosen;
        return null;
    }
    public double ViewYaw { get { return camera.Yaw; } }
    public double ViewPitch { get { return camera.Pitch; } }
    public double ViewDistance { get { return camera.Distance; } }
    public Point3D ViewCenter { get { return DqixModelWindowsGeometry.ToPoint3D(camera.Center); } }
    public int SelectedTimeOfDay { get { return Math.Max(0, time.SelectedIndex); } }
    /// <summary>True while the labelled collision switch in the toolbar is on.</summary>
    public bool IncludeCollision { get { return collisionLayer.Checked; } }
    public DqixCollision SelectedCollision { get; private set; }
    public string SelectedCollisionArea { get; private set; }
    public string SelectedCollisionMember { get; private set; }
    public string SelectedCollisionSource { get; private set; }
    public bool HasCollisionSelection { get { return SelectedCollision != null; } }
    public bool CollisionLayerVisible { get { return collisionView.Visible; } }
    /// <summary>True when the labelled switch is mounted in the toolbar, so a check can prove it.</summary>
    public bool HasCollisionLayer { get { return collisionLayer.Parent != null && !String.IsNullOrEmpty(collisionLayer.Name) && collisionLayer.Text.Length > 0; } }
    public Func<string, DqixPreviewExport.StillResult> ExportAction;
    // Writes the map's own decoded geometry (OBJ plus a JSON record) to the chosen folder. Takes the
    // map id, because the drawn image and the geometry come from the same map.
    public Func<string, string, DqixMapGeometryExport.Result> GeometryAction;
    // Phase-aware export hooks. When wired, the panel passes SelectedTimeOfDay explicitly so the
    // export carries the selected day phase to the exporter's int? timeOfDay overload.
    public Func<string, string, int?, DqixMapGeometryExport.Result> GeometryPhaseAction;
    // Writes the assembled glTF 2.0 scene (models, textures, materials, placed collision, missing markers).
    public Func<string, string, DqixMapGeometryExport.Result> SceneAction;
    public Func<string, string, int?, DqixMapGeometryExport.Result> ScenePhaseAction;
    // Task-based export hooks: the click handler awaits these so the window keeps painting, and the
    // operation carries a real cancellation token that the panel cancels when it is disposed.
    public Func<string, string, CancellationToken, System.Threading.Tasks.Task<DqixMapGeometryExport.Result>> GeometryTaskAction;
    public Func<string, string, int?, CancellationToken, System.Threading.Tasks.Task<DqixMapGeometryExport.Result>> GeometryPhaseTaskAction;
    public Func<string, string, CancellationToken, System.Threading.Tasks.Task<DqixMapGeometryExport.Result>> SceneTaskAction;
    public Func<string, string, int?, CancellationToken, System.Threading.Tasks.Task<DqixMapGeometryExport.Result>> ScenePhaseTaskAction;
    public bool AutoSelectFrom2DMap { get { return autoSelectMap.Checked; } set { autoSelectMap.Checked = value; } }
    public event Action<bool> AutoSelectFrom2DMapChanged;

    public DqixMapViewPanel(DqixModelOptions options, string mapRoot)
    {
        this.options = options; this.mapRoot = mapRoot;
        Dock = Forms.DockStyle.Fill;
        Forms.TableLayoutPanel layout = new Forms.TableLayoutPanel { Dock = Forms.DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        layout.ColumnStyles.Add(new Forms.ColumnStyle(Forms.SizeType.Percent, 100));
        layout.RowStyles.Add(new Forms.RowStyle(Forms.SizeType.AutoSize));
        layout.RowStyles.Add(new Forms.RowStyle(Forms.SizeType.Percent, 100));
        layout.RowStyles.Add(new Forms.RowStyle(Forms.SizeType.AutoSize));
        Forms.FlowLayoutPanel toolbar = new Forms.FlowLayoutPanel { Dock = Forms.DockStyle.Fill, AutoSize = true, WrapContents = true };
        toolbar.Controls.Add(new Forms.Label { Text = "Map", AutoSize = true, Margin = new Forms.Padding(4, 9, 2, 4) });
        picker.Width = 150; picker.DropDownStyle = Forms.ComboBoxStyle.DropDownList; picker.Name = "MapId";
        picker.AccessibleName = "Map id";
        toolbar.Controls.Add(picker);
        autoSelectMap.Margin = new Forms.Padding(8, 6, 4, 4);
        autoSelectMap.CheckedChanged += delegate { Action<bool> handler = AutoSelectFrom2DMapChanged; if (handler != null) handler(autoSelectMap.Checked); };
        toolbar.Controls.Add(autoSelectMap);
        exportButton.Text = "Export map image..."; exportButton.AutoSize = true; exportButton.Enabled = false;
        exportButton.Name = "ExportMapImage"; exportButton.AccessibleName = "Export the current map image as PNG";
        toolbar.Controls.Add(exportButton);
        geometryButton.Text = "Export map geometry..."; geometryButton.AutoSize = true; geometryButton.Enabled = false;
        geometryButton.Name = "ExportMapGeometry"; geometryButton.AccessibleName = "Export the current map's own geometry as OBJ, MTL, textures and JSON";
        toolbar.Controls.Add(geometryButton);
        sceneButton.Text = "Export glTF scene..."; sceneButton.AutoSize = true; sceneButton.Enabled = false;
        sceneButton.Name = "ExportMapScene"; sceneButton.AccessibleName = "Export the current map as an assembled glTF scene with textures, collision and missing markers";
        toolbar.Controls.Add(sceneButton);
        time.Name = "MapTimeOfDay"; time.DropDownStyle = Forms.ComboBoxStyle.DropDownList; time.Width = 96; time.Enabled = false;
        time.AccessibleName = "Day phase";
        time.AccessibleDescription = "Choose which of the four native day phases the map view shows.";
        toolbar.Controls.Add(time);
        fitButton.Text = "Fit"; fitButton.AutoSize = true; fitButton.Name = "FitMapView"; fitButton.Enabled = false;
        fitButton.AccessibleName = "Fit the whole map in the view";
        toolbar.Controls.Add(fitButton);
        focusButton.Text = "Focus selected"; focusButton.AutoSize = true; focusButton.Name = "FocusMapObject"; focusButton.Enabled = false;
        focusButton.AccessibleName = "Frame the selected object in the view";
        toolbar.Controls.Add(focusButton);
        collisionLayer.Margin = new Forms.Padding(8, 6, 4, 4);
        collisionLayer.CheckedChanged += delegate
        {
            if (collisionView == null) return;
            bool show = collisionLayer.Checked && SelectedCollision != null;
            collisionView.Visible = show;
            if (show) collisionView.BringToFront();
        };
        toolbar.Controls.Add(collisionLayer);
        canvas.Dock = Forms.DockStyle.Fill; canvas.SizeMode = Forms.PictureBoxSizeMode.Zoom;
        canvas.BackColor = System.Drawing.Color.FromArgb(28, 32, 42); canvas.Name = "MapCanvas";
        canvas.AccessibleName = "Map view";
        canvas.AccessibleDescription = "Left drag orbits, right drag pans, wheel zooms, double click fits the whole map.";
        status.AutoSize = true; status.Name = "MapViewStatus"; status.AutoEllipsis = true;
        status.Text = options == null ? "No prepared workspace: the map view needs a prepared ROM workspace." :
            "Pick a map id to load it. Left drag orbits, right drag pans, wheel zooms, double click fits. Geometry export writes the placed models and, while the collision layer is on, the area's .col2 surface.";
        viewHost.Controls.Add(canvas);
        viewHost.Controls.Add(collisionView);
        objects.Name = "MapObjects"; objects.Dock = Forms.DockStyle.Fill; objects.HideSelection = false;
        objects.AccessibleName = "Scene objects";
        objects.AccessibleDescription = "Scene hierarchy: BMBL groups, placed objects with their parent chain, and missing or incomplete parts.";
        // Contextual differing-copy selector: hidden for every map without differing carriers.
        versionPanel.Controls.Add(versionTitle);
        versionPanel.Controls.Add(versionList);
        body.Dock = Forms.DockStyle.Fill; body.Orientation = Forms.Orientation.Vertical;
        body.FixedPanel = Forms.FixedPanel.Panel1;
        // Give the split explicit bounds before a minimum size is set: a fresh SplitContainer starts at
        // SplitterDistance 50, and a larger Panel1MinSize would throw until the control is laid out.
        body.Size = new System.Drawing.Size(800, 400); body.SplitterDistance = 200;
        body.Panel1MinSize = 140; body.Panel2MinSize = 200;
        body.Panel1.Controls.Add(objects); body.Panel1.Controls.Add(versionPanel); body.Panel2.Controls.Add(viewHost);
        HandleCreated += delegate
        {
            try { body.SplitterDistance = Math.Max(body.Panel1MinSize, Math.Min(260, Math.Max(170, body.Width / 4))); } catch (ArgumentException) { } catch (InvalidOperationException) { }
        };
        layout.Controls.Add(toolbar, 0, 0); layout.Controls.Add(body, 0, 1); layout.Controls.Add(status, 0, 2);
        Controls.Add(layout);
        exportButton.Click += delegate { Guard(); };
        geometryButton.Click += delegate { GuardGeometry(); };
        sceneButton.Click += delegate { GuardScene(); };
        fitButton.Click += delegate { FitView(); };
        focusButton.Click += delegate { FocusSelected(); };
        settle.Interval = 160;
        settle.Tick += delegate { settle.Stop(); if (scene != null) RequestRender(false); };
        time.SelectedIndexChanged += delegate { if (changingTime || scene == null) return; RequestRender(false); UpdateStatus(); };
        objects.AfterSelect += delegate(object sender, Forms.TreeViewEventArgs e) { if (!changingTreeSelection) ApplyNodeSelection(e.Node); };
        canvas.MouseDown += delegate(object sender, Forms.MouseEventArgs e)
        {
            if (scene == null) return;
            canvas.Focus();
            if (e.Button == Forms.MouseButtons.Left) { orbiting = true; dragAt = e.Location; canvas.Capture = true; }
            else if (e.Button == Forms.MouseButtons.Right) { panning = true; dragAt = e.Location; canvas.Capture = true; }
        };
        canvas.MouseUp += delegate { orbiting = false; panning = false; canvas.Capture = false; };
        canvas.MouseMove += delegate(object sender, Forms.MouseEventArgs e)
        {
            if (scene == null) return;
            int dx = e.X - dragAt.X, dy = e.Y - dragAt.Y;
            if (dx == 0 && dy == 0) return;
            dragAt = e.Location;
            if (orbiting) OrbitView(dx * 0.01, dy * 0.01);
            else if (panning) PanView(dx, dy);
        };
        canvas.MouseWheel += delegate(object sender, Forms.MouseEventArgs e) { if (scene != null) ZoomView(e.Delta > 0 ? 0.85 : 1.0 / 0.85); };
        canvas.DoubleClick += delegate { FitView(); };
        canvas.Resize += delegate { if (scene != null) RequestRender(false); };
        canvas.MouseCaptureChanged += delegate { if (!canvas.Capture) { orbiting = false; panning = false; } };
        picker.SelectedIndexChanged += delegate
        {
            if (changingPicker) return;
            string chosen = picker.SelectedItem as string;
            if (!String.IsNullOrEmpty(chosen) && !String.Equals(area, chosen, StringComparison.Ordinal)) Start(chosen);
        };
        Populate();
    }

    void Populate()
    {
        if (options == null || String.IsNullOrEmpty(mapRoot) || !Directory.Exists(mapRoot)) return;
        List<string> ids = new List<string>();
        foreach (string path in Directory.GetFiles(mapRoot, "*.amdj")) ids.Add(Path.GetFileNameWithoutExtension(path));
        ids.Sort(StringComparer.Ordinal);
        allMapIds.Clear(); allMapIds.AddRange(ids);
        changingPicker = true;
        try { picker.Items.Clear(); foreach (string id in allMapIds) picker.Items.Add(id); picker.SelectedIndex = -1; }
        finally { changingPicker = false; }
    }
    string FindExistingMap(string mapId)
    {
        if (String.IsNullOrEmpty(mapId)) return null;
        foreach (string id in allMapIds) if (String.Equals(id, mapId, StringComparison.OrdinalIgnoreCase)) return id;
        return null;
    }

    public int MapCount { get { return picker.Items.Count; } }
    public int TotalMapCount { get { return allMapIds.Count; } }
    public string[] ListedMaps
    {
        get
        {
            string[] values = new string[picker.Items.Count];
            for (int i = 0; i < values.Length; i++) values[i] = picker.Items[i] as string;
            return values;
        }
    }
    public string SelectedMapId { get { return picker.SelectedItem as string; } }
    public bool HasMap(string mapId)
    {
        string existing = FindExistingMap(mapId);
        return existing != null && picker.Items.Contains(existing);
    }
    public bool HasAnyMap(string mapId) { return FindExistingMap(mapId) != null; }

    // Restricts the visible map list to the 3D areas associated with the selected 2D map.
    // Null restores every map in the map folder. The current drawn map and selection are kept when
    // they remain in the list; this method itself never starts a load.
    public void RestrictMapsTo(IEnumerable<string> mapIds)
    {
        string selected = picker.SelectedItem as string;
        HashSet<string> allowed = null;
        if (mapIds != null)
        {
            allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string id in mapIds) if (!String.IsNullOrEmpty(id)) allowed.Add(id);
        }
        changingPicker = true;
        try
        {
            picker.Items.Clear();
            foreach (string id in allMapIds) if (allowed == null || allowed.Contains(id)) picker.Items.Add(id);
            int index = -1;
            if (!String.IsNullOrEmpty(selected))
                for (int i = 0; i < picker.Items.Count; i++)
                    if (String.Equals(picker.Items[i] as string, selected, StringComparison.OrdinalIgnoreCase)) { index = i; break; }
            picker.SelectedIndex = index;
        }
        finally { changingPicker = false; }
    }
    public void ShowAllMaps() { RestrictMapsTo(null); }

    // Chooses an existing map id from the list; the existing picker handler loads it. Returns false
    // when this panel has no such map id, so a caller reports that instead of guessing.
    public bool SelectMap(string mapId)
    {
        string existing = FindExistingMap(mapId);
        if (existing == null || !picker.Items.Contains(existing)) return false;
        if (String.Equals(SelectedMapId, existing, StringComparison.Ordinal))
        {
            // A re-pick of the same map raises no picker event; reload it as a first pick does.
            Start(existing);
            return true;
        }
        picker.SelectedItem = existing;
        // A picker changed while its worker completion is already on the stack can update the
        // selection without raising SelectedIndexChanged. Start explicitly when it did not.
        if (Failed || !String.Equals(area, existing, StringComparison.Ordinal)) Start(existing);
        return true;
    }

    // Chooses one real differing-copy version for a texture. The first listed version remains the
    // default until a pick; a pick forces a fresh load so the render and export use the chosen one.
    public bool SelectTextureVersion(string texture, string source)
    {
        if (scene == null || String.IsNullOrEmpty(area) || String.IsNullOrEmpty(texture) || String.IsNullOrEmpty(source)) return false;
        DqixAreaScenes.TextureVersionOption match = null;
        foreach (DqixAreaScenes.TextureVersionOption option in scene.TextureVersionOptions)
            if (String.Equals(option.Texture, texture, StringComparison.Ordinal) &&
                (String.Equals(option.Source, source, StringComparison.OrdinalIgnoreCase) || option.Banks.Exists(b => String.Equals(b, source, StringComparison.OrdinalIgnoreCase)))) { match = option; break; }
        if (match == null) return false;
        Dictionary<string, string> map;
        if (!textureChoicesByArea.TryGetValue(area, out map)) { map = new Dictionary<string, string>(StringComparer.Ordinal); textureChoicesByArea[area] = map; }
        bool hadChoice = map.ContainsKey(texture);
        string current = null;
        if (!map.TryGetValue(texture, out current) && !scene.TextureVersionSelection.TryGetValue(texture, out current)) current = null;
        map[texture] = match.Source;
        DqixAreaScenes.SetExportTextureChoice(area, texture, match.Source);
        if (hadChoice && String.Equals(current, match.Source, StringComparison.OrdinalIgnoreCase)) return true;
        // Force a fresh load for this area while keeping the old resident scene available to retire.
        if (resident.ContainsKey(area)) residentKeys[area] = "";
        Start(area);
        return true;
    }

    void SyncExportChoices(DqixAreaScenes.Scene ready)
    {
        if (ready == null) return;
        DqixAreaScenes.ClearExportTextureChoices(ready.Area);
        foreach (KeyValuePair<string, string> pair in ready.TextureVersionSelection) DqixAreaScenes.SetExportTextureChoice(ready.Area, pair.Key, pair.Value);
    }

    static Bitmap LoadVersionPreview(string path)
    {
        if (String.IsNullOrEmpty(path) || !File.Exists(path)) return null;
        try
        {
            using (FileStream stream = File.OpenRead(path))
            using (Image image = Image.FromStream(stream))
                return new Bitmap(image);
        }
        catch (IOException) { return null; }
        catch (ArgumentException) { return null; }
    }

    void ClearTextureVersionSelector()
    {
        changingVersion = true;
        try
        {
            versionList.SuspendLayout();
            foreach (Forms.PictureBox preview in versionPreviewBoxes)
            {
                Image image = preview.Image; preview.Image = null; if (image != null) image.Dispose();
                preview.Dispose();
            }
            foreach (Forms.RadioButton radio in versionRadios) radio.Dispose();
            versionPreviewBoxes.Clear(); versionRadios.Clear(); versionList.Controls.Clear();
            versionPanel.Visible = false; versionPanel.Height = 0;
        }
        finally { changingVersion = false; versionList.ResumeLayout(); }
    }

    void BuildTextureVersionSelector(DqixAreaScenes.Scene ready)
    {
        ClearTextureVersionSelector();
        if (ready == null || ready.TextureVersionOptions.Count == 0) return;
        changingVersion = true;
        try
        {
            versionPanel.SuspendLayout(); versionList.SuspendLayout();
            versionTitle.Text = "Texture version (used in render and export):";
            int index = 0;
            foreach (DqixAreaScenes.TextureVersionOption option in ready.TextureVersionOptions)
            {
                index++;
                string chosen;
                Dictionary<string, string> chosenMap;
                if (!textureChoicesByArea.TryGetValue(ready.Area, out chosenMap)) chosenMap = null;
                if (chosenMap == null || !chosenMap.TryGetValue(option.Texture, out chosen)) { if (!ready.TextureVersionSelection.TryGetValue(option.Texture, out chosen)) chosen = option.Source; }
                bool selected = String.Equals(option.Source, chosen, StringComparison.OrdinalIgnoreCase) || option.Banks.Exists(b => String.Equals(b, chosen, StringComparison.OrdinalIgnoreCase));
                Forms.FlowLayoutPanel row = new Forms.FlowLayoutPanel { FlowDirection = Forms.FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = Forms.AutoSizeMode.GrowAndShrink, Margin = new Forms.Padding(0, 2, 0, 4) };
                Forms.PictureBox preview = new Forms.PictureBox { Width = 40, Height = 40, SizeMode = Forms.PictureBoxSizeMode.Zoom, BorderStyle = Forms.BorderStyle.FixedSingle, Margin = new Forms.Padding(0, 0, 0, 2), Name = "MapTextureVersionPreview_" + index.ToString(), AccessibleName = "Preview of " + option.Source };
                preview.Image = LoadVersionPreview(option.PreviewPath);
                versionPreviewBoxes.Add(preview);
                string label = option.Texture + " " + option.VersionIndex.ToString() + "/" + option.VersionCount.ToString() + ":\r\n" + option.Source;
                if (option.BankCount > 1) label += "\r\n(" + option.BankCount.ToString() + " identical banks)";
                Forms.RadioButton radio = new Forms.RadioButton { AutoCheck = false, AutoSize = true, MaximumSize = new System.Drawing.Size(240, 0), Name = "MapTextureVersion_" + index.ToString(), AccessibleName = label, AccessibleDescription = "Use this real carrier version for render and export", Tag = option, Text = label, Checked = selected, Margin = new Forms.Padding(0, 2, 0, 0) };
                radio.Click += delegate(object sender, EventArgs e)
                {
                    if (changingVersion) return;
                    Forms.RadioButton button = sender as Forms.RadioButton;
                    DqixAreaScenes.TextureVersionOption tag = button == null ? null : button.Tag as DqixAreaScenes.TextureVersionOption;
                    if (tag != null) SelectTextureVersion(tag.Texture, tag.Source);
                };
                row.Controls.Add(preview); row.Controls.Add(radio); versionList.Controls.Add(row); versionRadios.Add(radio);
            }
            versionList.PerformLayout();
            versionPanel.Height = versionTitle.PreferredHeight + 6 + versionList.PreferredSize.Height + 8;
            try { if (body.Width > 600 && body.SplitterDistance < 300) body.SplitterDistance = Math.Min(300, body.Width - body.Panel2MinSize); } catch (ArgumentException) { } catch (InvalidOperationException) { }
            versionPanel.Visible = true;
        }
        finally { changingVersion = false; versionList.ResumeLayout(); versionPanel.ResumeLayout(); }
    }

    // Clears the drawn map and states why no map is selected. Used when a 2D map has no drawable
    // linked 3D area; no exception is raised and the previous map is not left looking current.
    public void ClearSelection(string message)
    {
        if (cancel != null) { try { cancel.Cancel(); } catch (ObjectDisposedException) { } cancel = null; }
        CancelRender();
        generation++;
        ClearCollisionSelection();
        canvas.Image = null;
        if (image != null) { image.Dispose(); image = null; }
        picker.SelectedIndex = -1;
        ClearTextureVersionSelector();
        if (!String.IsNullOrEmpty(area)) { DqixAreaScenes.ClearExportTextureChoices(area); textureChoicesByArea.Remove(area); }
        area = null; lastError = null; scene = null; statusBase = null; renderSummary = null;
        SelectedPlacement = null; SelectedMissing = null;
        changingTreeSelection = true; try { objects.Nodes.Clear(); } finally { changingTreeSelection = false; }
        placementNodes.Clear(); missingNodes.Clear();
        changingTime = true; try { time.Items.Clear(); time.SelectedIndex = -1; time.Enabled = false; } finally { changingTime = false; }
        exportButton.Enabled = false; geometryButton.Enabled = false; sceneButton.Enabled = false; fitButton.Enabled = false; focusButton.Enabled = false;
        PartCount = 0; TriangleCount = 0; MarkerCount = 0; MissingCount = 0; LoadMilliseconds = 0;
        status.Text = String.IsNullOrEmpty(message) ? "No matching 3D map area." : message;
    }

    public void Start(string mapId)
    {
        if (options == null) throw new InvalidOperationException("No prepared workspace.");
        ClearCollisionSelection();
        if (cancel != null) { try { cancel.Cancel(); } catch (ObjectDisposedException) { } cancel = null; }
        CancelRender();
        if (!String.IsNullOrEmpty(area) && !String.Equals(area, mapId, StringComparison.OrdinalIgnoreCase)) DqixAreaScenes.ClearExportTextureChoices(area);
        ClearTextureVersionSelector();
        area = mapId; int mine = ++generation;
        lastError = null; statusBase = null; renderSummary = null; LastLoadSource = "loaded";
        canvas.Image = null; if (image != null) { image.Dispose(); image = null; }
        scene = null; SelectedPlacement = null; SelectedMissing = null;
        exportButton.Enabled = false; geometryButton.Enabled = false; sceneButton.Enabled = false; fitButton.Enabled = false; focusButton.Enabled = false;
        changingTime = true; try { time.Items.Clear(); time.SelectedIndex = -1; time.Enabled = false; } finally { changingTime = false; }
        changingTreeSelection = true; try { objects.Nodes.Clear(); } finally { changingTreeSelection = false; }
        placementNodes.Clear(); missingNodes.Clear();
        status.Text = "Loading " + mapId + " ...";
        // A recently loaded area is kept resident, so switching back does not decode and convert it again.
        string key = null; DqixAreaScenes.Scene cached = null;
        try
        {
            key = Fingerprint(mapId);
            if (!resident.TryGetValue(mapId, out cached) || residentKeys[mapId] != key) cached = null;
        }
        catch { cached = null; }
        if (cached != null)
        {
            LastLoadSource = "cache";
            Present(mine, cached, 0);
            return;
        }
        cancel = new CancellationTokenSource();
        CancellationToken token = cancel.Token; var source = cancel;
        Thread worker = new Thread(delegate()
        {
            try
            {
                System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
                IDictionary<string, string> choices = ChoicesFor(mapId);
                DqixAreaScenes.Scene loaded = DqixAreaScenes.Load(options, mapId, token, null, choices);
                watch.Stop();
                long milliseconds = watch.ElapsedMilliseconds;
                Post(delegate
                {
                    if (mine != generation) { loaded.Dispose(); return; }
                    cancel = null; source.Dispose();
                    SceneLoadCount++;
                    Remember(mapId, key, loaded);
                    Present(mine, loaded, milliseconds);
                }, delegate { loaded.Dispose(); source.Dispose(); });
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                if (mine != generation) return;
                // Published where it happens, for the same reason the picture is: a caller waiting for a
                // picture can then end its wait at once and report this sentence instead of a timeout.
                lastError = error.Message;
                Post(delegate { if (mine == generation) status.Text = mapId + ": " + error.Message; }, delegate { });
            }
        });
        worker.IsBackground = true;
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
    }

    // Runs the callback on the UI thread when a handle exists. A control with no handle yet runs it
    // directly, so a headless caller that pumps no message loop still gets the result.
    void Post(Action apply, Action discard)
    {
        if (IsDisposed) { discard(); return; }
        if (!IsHandleCreated) { apply(); return; }
        try { BeginInvoke(new Action(delegate { if (IsDisposed) discard(); else apply(); })); }
        catch (InvalidOperationException) { discard(); }
    }

    IDictionary<string, string> ChoicesFor(string mapId)
    {
        Dictionary<string, string> map;
        if (String.IsNullOrEmpty(mapId) || !textureChoicesByArea.TryGetValue(mapId, out map) || map.Count == 0) return null;
        return new Dictionary<string, string>(map, StringComparer.Ordinal);
    }

    string Fingerprint(string mapId)
    {
        string map = DqixAreaScenes.MapFolder(options.Workspace);
        string recipe = "area-thumb-hd-2\n" + mapId + "\n" + String.Join("\n", options.HelperHashes.OrderBy(h => h.Key).Select(h => h.Key + h.Value)) + "\n" +
            DqixModelResources.Hash(DqixAreaScenes.ResolveAmblPath(map, mapId, CancellationToken.None), CancellationToken.None) + "\n" +
            DqixModelResources.Hash(DqixModelResources.LocalPath(map, mapId + ".amdj"), CancellationToken.None);
        IDictionary<string, string> choices = ChoicesFor(mapId);
        if (choices != null) recipe += "\nchoices:" + String.Join(";", choices.OrderBy(c => c.Key, StringComparer.Ordinal).Select(c => c.Key + "=" + c.Value).ToArray());
        return DqixAssetContainers.Hash(Encoding.UTF8.GetBytes(recipe));
    }

    void Remember(string mapId, string key, DqixAreaScenes.Scene loaded)
    {
        DqixAreaScenes.Scene old;
        if (resident.TryGetValue(mapId, out old) && old != loaded) Retire(old);
        resident[mapId] = loaded; residentKeys[mapId] = key ?? "";
        recent.Remove(mapId); recent.Add(mapId);
        while (recent.Count > 3)
        {
            string victim = recent[0]; recent.RemoveAt(0);
            if (victim == mapId) continue;
            DqixAreaScenes.Scene evicted;
            if (resident.TryGetValue(victim, out evicted)) { resident.Remove(victim); residentKeys.Remove(victim); Retire(evicted); }
        }
    }

    static void Retire(DqixAreaScenes.Scene old)
    {
        if (old == null) return;
        System.Threading.Tasks.Task.Factory.StartNew(delegate { try { old.Dispose(); } catch (IOException) { } catch (UnauthorizedAccessException) { } });
    }

    void Present(int mine, DqixAreaScenes.Scene ready, long milliseconds)
    {
        if (mine != generation) return;
        scene = ready;
        recent.Remove(ready.Area); recent.Add(ready.Area);
        LoadMilliseconds = milliseconds;
        PartCount = 0; TriangleCount = 0; RenderSummaryReset();
        MarkerCount = ready.Missing.Count(m => m.Marker); MissingCount = ready.Missing.Count;
        int phase = ready.FirstVisibleTimeOfDay(); if (phase < 0) phase = 0;
        changingTime = true;
        try
        {
            time.Items.Clear();
            for (int i = 0; i < 4; i++) time.Items.Add("Day phase " + i);
            time.SelectedIndex = phase; time.Enabled = true;
        }
        finally { changingTime = false; }
        BuildTree(ready);
        BuildTextureVersionSelector(ready);
        SyncExportChoices(ready);
        fitButton.Enabled = true; focusButton.Enabled = false;
        SelectedPlacement = null; SelectedMissing = null;
        SetCameraBounds(CameraBounds(phase));
        camera.Yaw = 0.5; camera.Pitch = 0.15;
        camera.Fit(Aspect());
        statusBase = DescribeScene(ready, phase, milliseconds);
        UpdateStatus();
        RequestRender(false);
    }

    void RenderSummaryReset() { renderSummary = null; }

    static string DescribeScene(DqixAreaScenes.Scene ready, int phase, long milliseconds)
    {
        string text = ready.Area + ": " + ready.Instances + " placed objects, " + ready.Placements.Count + " placements, " + ready.Resources + " resources";
        int markers = ready.Missing.Count(m => m.Marker);
        if (ready.Missing.Count > 0) text += ", " + ready.Missing.Count + " missing or incomplete (" + markers + " marker" + (markers == 1 ? "" : "s") + ")";
        else text += ", no missing parts";
        if (phase < 0) text += "; no visible model geometry in any day phase";
        else if (phase != 0) text += "; day phase " + phase + " is the first phase with visible geometry";
        text += milliseconds > 0 ? "; loaded in " + milliseconds + " ms" : "; loaded from cache";
        return text + ".";
    }

    void UpdateStatus()
    {
        if (statusBase == null) return;
        string text = statusBase;
        if (renderSummary != null) text += " " + renderSummary;
        if (!String.IsNullOrEmpty(renderBackendStatus)) text += " Renderer: " + renderBackendStatus + ".";
        if (scene != null) text += " Day phase " + SelectedTimeOfDay + ".";
        if (scene != null && scene.TextureVersionOptions.Count > 0)
        {
            List<string> reported = new List<string>();
            foreach (DqixAreaScenes.TextureVersionOption option in scene.TextureVersionOptions)
            {
                if (reported.Contains(option.Texture)) continue;
                reported.Add(option.Texture);
                string chosen = SelectedTextureVersion(option.Texture);
                DqixAreaScenes.TextureVersionOption selected = null;
                foreach (DqixAreaScenes.TextureVersionOption candidate in scene.TextureVersionOptions)
                    if (String.Equals(candidate.Texture, option.Texture, StringComparison.Ordinal) &&
                        (String.Equals(candidate.Source, chosen, StringComparison.OrdinalIgnoreCase) || candidate.Banks.Exists(b => String.Equals(b, chosen, StringComparison.OrdinalIgnoreCase)))) { selected = candidate; break; }
                if (selected != null) text += " Texture version " + selected.Texture + ": " + selected.Source + " (" + selected.VersionIndex.ToString() + " of " + selected.VersionCount.ToString() + ").";
            }
        }
        if (SelectedPlacement != null) text += " Selected: " + PlacementDetail(SelectedPlacement);
        else if (SelectedMissing != null) text += " Selected: " + MissingDetail(SelectedMissing);
        status.Text = text;
    }

    static string PlacementDetail(DqixAreaScenes.PlacementInfo p)
    {
        Point3D origin = p.World.Transform(new Point3D(0, 0, 0));
        string name = !String.IsNullOrEmpty(p.ResourceName) ? p.ResourceName : (!String.IsNullOrEmpty(p.InstanceName) ? p.InstanceName : "resource_" + p.ResourceKey);
        return name + " (" + p.Kind + ", group " + p.Group + ", script " + p.ScriptIndex + " key " + p.Key + ", parent " + p.ParentKey
            + ", origin " + origin.X.ToString("0.00", CultureInfo.InvariantCulture) + ", " + origin.Y.ToString("0.00", CultureInfo.InvariantCulture)
            + ", " + origin.Z.ToString("0.00", CultureInfo.InvariantCulture) + ").";
    }

    static string MissingDetail(DqixAreaScenes.MissingComponent m)
    {
        string text = m.Kind + " " + m.Name;
        if (m.HasWorld) text += " at " + m.WorldPosition.X.ToString("0.00", CultureInfo.InvariantCulture) + ", " + m.WorldPosition.Y.ToString("0.00", CultureInfo.InvariantCulture) + ", " + m.WorldPosition.Z.ToString("0.00", CultureInfo.InvariantCulture);
        if (!String.IsNullOrEmpty(m.Detail)) text += ": " + m.Detail;
        return text + ".";
    }

    static long ScopeKey(int scriptIndex, int key) { return ((long)scriptIndex << 32) | (uint)key; }

    static string PlacementLabel(DqixAreaScenes.PlacementInfo p)
    {
        string name = !String.IsNullOrEmpty(p.ResourceName) ? p.ResourceName : (!String.IsNullOrEmpty(p.InstanceName) ? p.InstanceName : "resource_" + p.ResourceKey);
        string label = name + " [p" + p.Key + "]";
        if (p.Kind != "model") label += " (" + p.Kind + ")";
        if (p.RotationUnsupported) label += " (rotation unsupported)";
        else if ((p.Flags & 0x10) != 0 || (p.Flags & 0x0F) == 0) label += " (hidden in every phase)";
        return label;
    }

    static string MissingLabel(DqixAreaScenes.MissingComponent m)
    {
        return m.Kind + ": " + m.Name + (m.Marker ? " (marker)" : "");
    }

    void BuildTree(DqixAreaScenes.Scene ready)
    {
        changingTreeSelection = true;
        objects.BeginUpdate();
        try
        {
            objects.Nodes.Clear(); placementNodes.Clear(); missingNodes.Clear();
            var groupNodes = new Dictionary<int, Forms.TreeNode>();
            foreach (var g in ready.Groups)
            {
                Forms.TreeNode node = new Forms.TreeNode("group " + g.Name); node.Tag = g;
                objects.Nodes.Add(node); groupNodes[g.Index] = node;
            }
            // All placement nodes are created first, then attached, so a parent that appears later in the
            // accepted placement list still owns its children. Parent lookup is scoped to the BMDJ script.
            foreach (var p in ready.Placements)
            {
                Forms.TreeNode node = new Forms.TreeNode(PlacementLabel(p)); node.Tag = p;
                placementNodes[ScopeKey(p.ScriptIndex, p.Key)] = node;
            }
            foreach (var p in ready.Placements)
            {
                Forms.TreeNode node = placementNodes[ScopeKey(p.ScriptIndex, p.Key)];
                Forms.TreeNode parent = null;
                if (p.ParentKey >= 0) placementNodes.TryGetValue(ScopeKey(p.ScriptIndex, p.ParentKey), out parent);
                if (parent == null) groupNodes.TryGetValue(p.GroupIndex, out parent);
                if (parent == null) objects.Nodes.Add(node); else parent.Nodes.Add(node);
            }
            if (ready.Missing.Count > 0)
            {
                Forms.TreeNode missRoot = new Forms.TreeNode("Missing or incomplete (" + ready.Missing.Count + ")");
                objects.Nodes.Add(missRoot);
                foreach (var m in ready.Missing)
                {
                    Forms.TreeNode node = new Forms.TreeNode(MissingLabel(m)); node.Tag = m;
                    missingNodes[m] = node; missRoot.Nodes.Add(node);
                }
            }
        }
        finally { objects.EndUpdate(); changingTreeSelection = false; }
    }

    void ApplyNodeSelection(Forms.TreeNode node)
    {
        Forms.TreeNode current = node ?? objects.SelectedNode;
        ApplySelection(current == null ? null : current.Tag as DqixAreaScenes.PlacementInfo,
            current == null ? null : current.Tag as DqixAreaScenes.MissingComponent);
    }

    void ApplySelection(DqixAreaScenes.PlacementInfo placement, DqixAreaScenes.MissingComponent missing)
    {
        SelectedPlacement = placement; SelectedMissing = missing;
        focusButton.Enabled = placement != null || missing != null;
        UpdateStatus();
        if (scene != null) RequestRender(false);
    }

    // Selects one accepted BMDJ placement by its script index and local key; the tree and the 3D view follow.
    public bool SelectPlacement(int scriptIndex, int key)
    {
        if (scene == null) return false;
        DqixAreaScenes.PlacementInfo found = null;
        foreach (var p in scene.Placements) if (p.ScriptIndex == scriptIndex && p.Key == key) { found = p; break; }
        if (found == null) return false;
        Forms.TreeNode node;
        if (placementNodes.TryGetValue(ScopeKey(scriptIndex, key), out node))
        {
            changingTreeSelection = true;
            try { objects.SelectedNode = node; if (objects.IsHandleCreated) node.EnsureVisible(); }
            finally { changingTreeSelection = false; }
        }
        ApplySelection(found, null);
        return true;
    }

    // Selects a named missing or incomplete entry so its marker position can be framed and inspected.
    public bool SelectMissing(string kind, string name)
    {
        if (scene == null) return false;
        foreach (var m in scene.Missing)
            if (m.Kind == kind && m.Name == name)
            {
                Forms.TreeNode node;
                if (missingNodes.TryGetValue(m, out node))
                {
                    changingTreeSelection = true;
                    try { objects.SelectedNode = node; if (objects.IsHandleCreated) node.EnsureVisible(); }
                    finally { changingTreeSelection = false; }
                }
                ApplySelection(null, m);
                return true;
            }
        return false;
    }

    // Chooses one of the four native day phases. Returns false without a loaded scene or for a value outside 0..3.
    public bool SetTimeOfDay(int value)
    {
        if (scene == null || value < 0 || value > 3) return false;
        if (value == time.SelectedIndex) return true;
        changingTime = true;
        try { time.SelectedIndex = value; } finally { changingTime = false; }
        RequestRender(false); UpdateStatus(); return true;
    }

    public void FitView()
    {
        if (scene == null) return;
        SetCameraBounds(CameraBounds(Math.Max(0, time.SelectedIndex)));
        camera.Yaw = 0.5; camera.Pitch = 0.15;
        camera.Fit(Aspect());
        RequestRender(false);
    }

    Rect3D CameraBounds(int phase)
    {
        if (scene == null) return Rect3D.Empty;
        List<System.Numerics.Vector3> points = new List<System.Numerics.Vector3>();
        foreach (DqixAreaScenes.PartState state in scene.States)
        {
            DqixModelPart part = state.Part;
            if ((state.Flags & 0x10) != 0 || (state.Flags & (1 << phase)) == 0 || part == null ||
                part.Positions == null || part.Positions.Count == 0 || part.Indices == null || part.Indices.Count < 3) continue;
            points.AddRange(part.Positions);
        }
        points = DqixModelCameraBounds.WithoutOutliers(points);
        Rect3D bounds = Rect3D.Empty;
        foreach (System.Numerics.Vector3 point in points) bounds.Union(DqixModelWindowsGeometry.ToPoint3D(point));
        return bounds.IsEmpty ? scene.Bounds : bounds;
    }

    void SetCameraBounds(Rect3D bounds)
    {
        if (bounds.IsEmpty) return;
        camera.Center = new System.Numerics.Vector3((float)(bounds.X + bounds.SizeX / 2), (float)(bounds.Y + bounds.SizeY / 2), (float)(bounds.Z + bounds.SizeZ / 2));
        double radius = Math.Sqrt(bounds.SizeX * bounds.SizeX + bounds.SizeY * bounds.SizeY + bounds.SizeZ * bounds.SizeZ) / 2;
        camera.Radius = radius > 0.0001 ? radius : 1;
    }

    public void OrbitView(double horizontal, double vertical)
    {
        camera.Orbit(horizontal, vertical);
        Interact();
    }

    public void ZoomView(double factor)
    {
        camera.Zoom(factor);
        Interact();
    }

    public void PanView(double dxPixels, double dyPixels)
    {
        System.Numerics.Vector3 forward = camera.Center - camera.Position;
        if (forward.LengthSquared() < 1e-12f) forward = new System.Numerics.Vector3(0, 0, -1);
        forward = System.Numerics.Vector3.Normalize(forward);
        System.Numerics.Vector3 right = System.Numerics.Vector3.Cross(forward, new System.Numerics.Vector3(0, 1, 0));
        if (right.LengthSquared() < 1e-12f) right = new System.Numerics.Vector3(1, 0, 0);
        right = System.Numerics.Vector3.Normalize(right);
        System.Numerics.Vector3 up = System.Numerics.Vector3.Normalize(System.Numerics.Vector3.Cross(right, forward));
        double scale = camera.Distance * 2 * Math.Tan(camera.FieldOfView * Math.PI / 360.0) / Math.Max(1, PixelHeight());
        camera.Center = camera.Center - right * (float)(dxPixels * scale) + up * (float)(dyPixels * scale);
        Interact();
    }

    // Frames the selected object: its part bounds when it draws geometry, else its explicit origin cross.
    public bool FocusSelected()
    {
        if (scene == null) return false;
        DqixAreaScenes.PlacementInfo placement = SelectedPlacement; DqixAreaScenes.MissingComponent missing = SelectedMissing;
        if (placement == null && missing == null) return false;
        Rect3D bounds = placement != null ? scene.BoundsOfPlacement(placement) : Rect3D.Empty;
        if (!bounds.IsEmpty)
        {
            camera.Center = new System.Numerics.Vector3((float)(bounds.X + bounds.SizeX / 2), (float)(bounds.Y + bounds.SizeY / 2), (float)(bounds.Z + bounds.SizeZ / 2));
            double radius = Math.Sqrt(bounds.SizeX * bounds.SizeX + bounds.SizeY * bounds.SizeY + bounds.SizeZ * bounds.SizeZ) / 2;
            camera.Radius = radius > 0.05 ? radius : 0.5;
        }
        else
        {
            camera.Center = DqixModelWindowsGeometry.ToVector3(placement != null ? placement.World.Transform(new Point3D(0, 0, 0)) : missing.WorldPosition);
            camera.Radius = Math.Max(0.25, camera.Radius * 0.25);
        }
        camera.Fit(Aspect());
        RequestRender(false);
        return true;
    }

    void Interact()
    {
        if (scene == null) return;
        interacting = true;
        settle.Stop(); settle.Start();
        RequestRender(true);
    }

    int PixelWidth() { return canvas.Width > 0 ? Math.Min(1280, Math.Max(64, canvas.Width)) : 768; }
    int PixelHeight() { return canvas.Height > 0 ? Math.Min(960, Math.Max(64, canvas.Height)) : 768; }
    double Aspect() { return Math.Max(0.1, PixelWidth() / (double)Math.Max(1, PixelHeight())); }

    void CancelRender()
    {
        renderGeneration++;
        if (renderCancel != null)
        {
            CancellationTokenSource old = renderCancel; renderCancel = null;
            try { old.Cancel(); } catch (ObjectDisposedException) { }
        }
    }

    void RequestRender(bool fast)
    {
        if (scene == null) return;
        CancelRender();
        interacting = fast;
        DqixAreaScenes.Scene source = scene;
        int phase = SelectedTimeOfDay;
        DqixAreaScenes.PlacementInfo placement = SelectedPlacement;
        DqixAreaScenes.MissingComponent missing = SelectedMissing;
        DqixModelCamera view = new DqixModelCamera { Center = camera.Center, Radius = camera.Radius, Distance = camera.Distance,
            Yaw = camera.Yaw, Pitch = camera.Pitch, FieldOfView = camera.FieldOfView, NearFactor = camera.NearFactor, FarFactor = camera.FarFactor };
        int width = PixelWidth(), height = PixelHeight();
        bool supersample = !fast && width * height <= 420000;
        string backendSource;
        Dqix.Rendering.RenderBackendKind requestedBackend = Dqix.Rendering.RenderBackendSelector.Resolve(null, out backendSource);
        bool requestGpu = requestedBackend != Dqix.Rendering.RenderBackendKind.Software;
        string selectionReason = requestedBackend == Dqix.Rendering.RenderBackendKind.Auto
            ? "automatic static map-scene preview" : backendSource + " override";
        int request = ++renderGeneration;
        CancellationTokenSource cts = new CancellationTokenSource(); renderCancel = cts; CancellationToken token = cts.Token;
        System.Threading.Tasks.Task.Factory.StartNew(delegate
        {
            System.Diagnostics.Stopwatch renderClock = System.Diagnostics.Stopwatch.StartNew();
            Bitmap bitmap = null; string failure = null; int triangles = 0, parts = 0, untextured = 0;
            double gpuContextMs = 0.0, gpuShaderMs = 0.0;
            double sceneEvaluationMs = 0.0, bitmapConversionMs = 0.0;
            string frameBackendStatus = "";
            try
            {
                DqixModelRasterOptions raster = DqixAreaScenes.SceneRasterOptions(supersample);
                DqixModelFrame frame = new DqixModelFrame(width, height, 28, 32, 42);
                lock (source)
                {
                    System.Diagnostics.Stopwatch evaluationWatch = System.Diagnostics.Stopwatch.StartNew();
                    List<DqixModelPart> evaluated = source.Evaluate(phase, 0);
                    evaluationWatch.Stop(); sceneEvaluationMs = evaluationWatch.Elapsed.TotalMilliseconds;
                    parts = evaluated.Count; untextured = source.UntexturedParts;
                    AddSelectionOverlay(raster, source, placement, missing, view);
                    bool gpuDrawn = false;
                    string drawnReason = selectionReason;
                    if (requestGpu)
                    {
                        try
                        {
                            lock (gpuRenderGate)
                            {
                                if (gpuViewport == null) gpuViewport = new DqixGpuViewport();
                                gpuMesh.Parts.Clear(); gpuMesh.Parts.AddRange(evaluated);
                                gpuDrawn = gpuViewport.TryRenderStaticParts(gpuMesh, view, raster,
                                    delegate(DqixModelPart part) { return source.Texture(part); }, frame, out triangles);
                                gpuContextMs = gpuViewport.LastContextCreateMilliseconds;
                                gpuShaderMs = gpuViewport.LastShaderCompileLinkMilliseconds;
                                if (!gpuDrawn) drawnReason = "GPU init/draw failed; software fallback: " +
                                    (!String.IsNullOrEmpty(gpuViewport.FailureReason) ? gpuViewport.FailureReason : gpuViewport.FallbackReason);
                            }
                        }
                        catch (Exception gpuError) { drawnReason = "GPU init/draw failed; software fallback: " + gpuError.Message; gpuDrawn = false; }
                    }
                    if (gpuDrawn && (raster.OverlayLines.Count > 0 || raster.BoundsLines.Count > 0 || raster.MarkerLines.Count > 0))
                    {
                        DqixModelFrame overlay = new DqixModelFrame(width, height, 28, 32, 42);
                        DqixModelRasterizer.Render(overlay, view, new List<DqixModelPart>(), null, raster, token);
                        for (int pixel = 0; pixel < frame.Pixels.Length; pixel += 4)
                            if (overlay.Pixels[pixel] != 42 || overlay.Pixels[pixel + 1] != 32 || overlay.Pixels[pixel + 2] != 28)
                            { frame.Pixels[pixel] = overlay.Pixels[pixel]; frame.Pixels[pixel + 1] = overlay.Pixels[pixel + 1]; frame.Pixels[pixel + 2] = overlay.Pixels[pixel + 2]; }
                        drawnReason += "; software selection overlay composited";
                    }
                    if (!gpuDrawn)
                        triangles = DqixModelRasterizer.Render(frame, view, evaluated, delegate(DqixModelPart part) { return source.Texture(part); }, raster, token);
                    frameBackendStatus = (gpuDrawn ? "GPU drew; " : "software drew; ") + drawnReason;
                }
                System.Diagnostics.Stopwatch bitmapWatch = System.Diagnostics.Stopwatch.StartNew();
                bitmap = ToBitmap(frame);
                bitmapWatch.Stop(); bitmapConversionMs = bitmapWatch.Elapsed.TotalMilliseconds;
                renderClock.Stop();
            }
            catch (OperationCanceledException) { }
            catch (Exception error) { failure = error.Message; }
            Bitmap drawn = bitmap; string renderFailure = failure; int tri = triangles, pc = parts, un = untextured;
            double frameElapsedMs = renderClock.Elapsed.TotalMilliseconds;
            long postStartTicks = System.Diagnostics.Stopwatch.GetTimestamp();
            if (requestGpu) frameBackendStatus += "; context " + gpuContextMs.ToString("0.###", CultureInfo.InvariantCulture) + " ms; shader " + gpuShaderMs.ToString("0.###", CultureInfo.InvariantCulture) + " ms";
            Post(delegate
            {
                if (renderCancel == cts) renderCancel = null;
                if (request != renderGeneration || source != scene) { if (drawn != null) drawn.Dispose(); cts.Dispose(); return; }
                if (renderFailure != null) { status.Text = source.Area + ": render failed: " + renderFailure; cts.Dispose(); return; }
                if (drawn == null) { cts.Dispose(); return; }
                Bitmap old = image; image = drawn; canvas.Image = drawn; if (old != null && old != drawn) old.Dispose();
                renderBackendStatus = frameBackendStatus;
                exportButton.Enabled = !exportRunning;
                geometryButton.Enabled = !exportRunning && HasGeometryAction;
                sceneButton.Enabled = !exportRunning && HasSceneAction;
                PartCount = pc; TriangleCount = tri; RenderCount++;
                renderSummary = pc + " parts, " + tri + " triangles, " + un + " untextured.";
                LastRenderFrameMilliseconds = frameElapsedMs;
                LastSceneEvaluationMilliseconds = sceneEvaluationMs;
                LastBitmapConversionMilliseconds = bitmapConversionMs;
                LastUiDispatchMilliseconds = (System.Diagnostics.Stopwatch.GetTimestamp() - postStartTicks) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                System.Diagnostics.Trace.WriteLine("DQIX map preview renderer: " + renderBackendStatus);
                UpdateStatus();
                cts.Dispose();
            }, delegate { if (drawn != null) drawn.Dispose(); cts.Dispose(); });
        });
    }

    static void AddSelectionOverlay(DqixModelRasterOptions raster, DqixAreaScenes.Scene source, DqixAreaScenes.PlacementInfo placement,
        DqixAreaScenes.MissingComponent missing, DqixModelCamera view)
    {
        if (placement != null)
        {
            Rect3D bounds = source.BoundsOfPlacement(placement);
            if (!bounds.IsEmpty)
            {
                double x0 = bounds.X, y0 = bounds.Y, z0 = bounds.Z, x1 = bounds.X + bounds.SizeX, y1 = bounds.Y + bounds.SizeY, z1 = bounds.Z + bounds.SizeZ;
                System.Numerics.Vector3[] corners = { new System.Numerics.Vector3((float)x0, (float)y0, (float)z0), new System.Numerics.Vector3((float)x1, (float)y0, (float)z0), new System.Numerics.Vector3((float)x1, (float)y1, (float)z0), new System.Numerics.Vector3((float)x0, (float)y1, (float)z0),
                    new System.Numerics.Vector3((float)x0, (float)y0, (float)z1), new System.Numerics.Vector3((float)x1, (float)y0, (float)z1), new System.Numerics.Vector3((float)x1, (float)y1, (float)z1), new System.Numerics.Vector3((float)x0, (float)y1, (float)z1) };
                int[,] edges = { { 0, 1 }, { 1, 2 }, { 2, 3 }, { 3, 0 }, { 4, 5 }, { 5, 6 }, { 6, 7 }, { 7, 4 }, { 0, 4 }, { 1, 5 }, { 2, 6 }, { 3, 7 } };
                for (int i = 0; i < 12; i++) raster.BoundsLines.Add(new[] { corners[edges[i, 0]], corners[edges[i, 1]] });
                return;
            }
            AddCross(raster.OverlayLines, DqixModelWindowsGeometry.ToVector3(placement.World.Transform(new Point3D(0, 0, 0))), Math.Max(0.3, view.Radius * 0.05));
        }
        else if (missing != null && missing.HasWorld)
            AddCross(raster.OverlayLines, DqixModelWindowsGeometry.ToVector3(missing.WorldPosition), Math.Max(0.3, view.Radius * 0.05));
    }

    static void AddCross(List<System.Numerics.Vector3[]> lines, System.Numerics.Vector3 p, double size)
    {
        lines.Add(new[] { new System.Numerics.Vector3(p.X - (float)size, p.Y, p.Z), new System.Numerics.Vector3(p.X + (float)size, p.Y, p.Z) });
        lines.Add(new[] { new System.Numerics.Vector3(p.X, p.Y - (float)size, p.Z), new System.Numerics.Vector3(p.X, p.Y + (float)size, p.Z) });
        lines.Add(new[] { new System.Numerics.Vector3(p.X, p.Y, p.Z - (float)size), new System.Numerics.Vector3(p.X, p.Y, p.Z + (float)size) });
    }

    static Bitmap ToBitmap(DqixModelFrame frame)
    {
        Bitmap bitmap = new Bitmap(frame.Width, frame.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        Rectangle all = new Rectangle(0, 0, frame.Width, frame.Height);
        System.Drawing.Imaging.BitmapData data = bitmap.LockBits(all, System.Drawing.Imaging.ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try { System.Runtime.InteropServices.Marshal.Copy(frame.Pixels, 0, data.Scan0, frame.Pixels.Length); }
        finally { bitmap.UnlockBits(data); }
        return bitmap;
    }

    // Selects one exact .col2 member of an area archive and shows its wireframe in the Maps 3D
    // collision layer. The caller supplies the row's own bytes; no other .col2 member is substituted.
    public bool SelectCollisionMember(string areaId, string memberName, byte[] bytes, string source)
    {
        if (String.IsNullOrEmpty(areaId)) return false;
        string existing = FindExistingMap(areaId);
        if (existing == null) return false;
        DqixCollision parsed = DqixCollision.Read(bytes, source ?? memberName ?? existing);
        SelectedCollisionArea = existing;
        SelectedCollisionMember = memberName ?? "";
        SelectedCollisionSource = source ?? "";
        SelectedCollision = parsed;
        collisionView.Collision = parsed;
        collisionView.ShowCollision = true;
        collisionView.Visible = collisionLayer.Checked;
        if (collisionView.Visible) collisionView.BringToFront();
        string note = "Collision " + existing + " / " + SelectedCollisionMember + ": " + parsed.Summary()
            + " Exact .col2 row selected in the 3D collision layer; wireframe only, no model view change.";
        status.Text = note;
        status.AccessibleDescription = note;
        collisionView.AccessibleDescription = note;
        return true;
    }

    public void ClearCollisionSelection()
    {
        SelectedCollision = null; SelectedCollisionArea = null; SelectedCollisionMember = null; SelectedCollisionSource = null;
        collisionView.Collision = null; collisionView.Visible = false;
    }

    public Bitmap SnapshotCollisionImage()
    {
        if (SelectedCollision == null) return null;
        return collisionView.RenderToBitmap(Math.Max(320, collisionView.Width), Math.Max(240, collisionView.Height));
    }

    public Bitmap SnapshotImage() { return image == null ? null : new Bitmap(image); }
    public bool Ready { get { return image != null; } }
    /// <summary>The reason the last attempt drew nothing, or null. Null while a draw is in progress.</summary>
    public string LastError { get { return lastError; } }
    /// <summary>True when the last attempt ended in an error, so a waiting caller can stop at once.</summary>
    public bool Failed { get { return lastError != null; } }
    public string CurrentMap { get { return area; } }

    public DqixPreviewExport.StillResult Export(string parent)
    {
        if (image == null) throw new InvalidOperationException("No map is drawn yet.");
        if (ExportAction == null) throw new InvalidOperationException("Map export is not wired.");
        DqixPreviewExport.StillResult result = ExportAction(parent);
        FileInfo written = new FileInfo(result.PngPath);
        status.Text = "Exported " + Path.GetFileName(result.PngPath) + " (" + written.Length.ToString("N0") + " bytes).";
        return result;
    }

    public string StatusLine { get { return status.Text; } }

    bool HasGeometryAction { get { return GeometryAction != null || GeometryPhaseAction != null || GeometryTaskAction != null || GeometryPhaseTaskAction != null; } }
    bool HasSceneAction { get { return SceneAction != null || ScenePhaseAction != null || SceneTaskAction != null || ScenePhaseTaskAction != null; } }

    void SetExportBusy(bool busy)
    {
        exportRunning = busy;
        if (IsDisposed) return;
        if (busy)
        {
            exportButton.Enabled = false; geometryButton.Enabled = false; sceneButton.Enabled = false;
        }
        else
        {
            exportButton.Enabled = scene != null && ExportAction != null;
            geometryButton.Enabled = scene != null && HasGeometryAction;
            sceneButton.Enabled = scene != null && HasSceneAction;
        }
    }

    // The click handler awaits this export, so a long write never blocks the message loop and a
    // second click cannot start a duplicate export. The token is cancelled when the panel closes.
    public async System.Threading.Tasks.Task<DqixMapGeometryExport.Result> ExportGeometryToAsync(string folder)
    {
        if (String.IsNullOrEmpty(area)) throw new InvalidOperationException("Pick a map first.");
        if (!HasGeometryAction) throw new InvalidOperationException("Map geometry export is not wired.");
        if (exportRunning) throw new InvalidOperationException("An export is already running.");
        string mapId = area; int? timeOfDay = SelectedTimeOfDay; CancellationToken token = exportCancel.Token;
        SetExportBusy(true);
        try
        {
            DqixMapGeometryExport.Result written;
            if (GeometryPhaseTaskAction != null) written = await GeometryPhaseTaskAction(mapId, folder, timeOfDay, token);
            else if (GeometryTaskAction != null) written = await GeometryTaskAction(mapId, folder, token);
            else
            {
                Func<string, string, int?, DqixMapGeometryExport.Result> phase = GeometryPhaseAction;
                Func<string, string, DqixMapGeometryExport.Result> plain = GeometryAction;
                written = await System.Threading.Tasks.Task.Run(delegate
                {
                    token.ThrowIfCancellationRequested();
                    return phase != null ? phase(mapId, folder, timeOfDay) : plain(mapId, folder);
                }, token);
            }
            status.Text = SuccessLine(written);
            return written;
        }
        catch (OperationCanceledException) { status.Text = "Geometry export cancelled."; throw; }
        catch (Exception error) { status.Text = error.Message; throw; }
        finally { SetExportBusy(false); }
    }

    public async System.Threading.Tasks.Task<DqixMapGeometryExport.Result> ExportSceneToAsync(string folder)
    {
        if (String.IsNullOrEmpty(area)) throw new InvalidOperationException("Pick a map first.");
        if (!HasSceneAction) throw new InvalidOperationException("Map scene export is not wired.");
        if (exportRunning) throw new InvalidOperationException("An export is already running.");
        string mapId = area; int? timeOfDay = SelectedTimeOfDay; CancellationToken token = exportCancel.Token;
        SetExportBusy(true);
        try
        {
            DqixMapGeometryExport.Result written;
            if (ScenePhaseTaskAction != null) written = await ScenePhaseTaskAction(mapId, folder, timeOfDay, token);
            else if (SceneTaskAction != null) written = await SceneTaskAction(mapId, folder, token);
            else
            {
                Func<string, string, int?, DqixMapGeometryExport.Result> phase = ScenePhaseAction;
                Func<string, string, DqixMapGeometryExport.Result> plain = SceneAction;
                written = await System.Threading.Tasks.Task.Run(delegate
                {
                    token.ThrowIfCancellationRequested();
                    return phase != null ? phase(mapId, folder, timeOfDay) : plain(mapId, folder);
                }, token);
            }
            status.Text = SceneSuccessLine(written);
            return written;
        }
        catch (OperationCanceledException) { status.Text = "Map scene export cancelled."; throw; }
        catch (Exception error) { status.Text = error.Message; throw; }
        finally { SetExportBusy(false); }
    }

    // The work behind "Export map geometry", without the folder dialog, so a self-test drives exactly
    // this path and reads its status line. A refusal throws the exporter's own message.
    public DqixMapGeometryExport.Result ExportGeometryTo(string folder)
    {
        if (String.IsNullOrEmpty(area)) throw new InvalidOperationException("Pick a map first.");
        if (GeometryAction == null && GeometryPhaseAction == null) throw new InvalidOperationException("Map geometry export is not wired.");
        int? timeOfDay = SelectedTimeOfDay;
        DqixMapGeometryExport.Result written;
        try { written = GeometryPhaseAction != null ? GeometryPhaseAction(area, folder, timeOfDay) : GeometryAction(area, folder); }
        catch (Exception error)
        {
            // The refusal text is the exporter's own and starts with "Export refused:". Put it on the
            // panel line as well, so the reason is visible where the user pressed the button.
            status.Text = error.Message;
            throw;
        }
        status.Text = SuccessLine(written);
        return written;
    }

    static string SuccessLine(DqixMapGeometryExport.Result written)
    {
        string collision = written.CollisionTriangles > 0
            ? written.CollisionParts.ToString("N0") + " placed .col2 collision part(s), " + written.CollisionTriangles.ToString("N0") + " triangles"
            : "no collision geometry written (collision layer off or the area has no readable .col2 member)";
        return "Exported " + Path.GetFileName(written.ModelPath) + " (" + written.ModelParts.ToString("N0") + " parts, " +
            written.ModelVertices.ToString("N0") + " vertices, " + written.ModelTriangles.ToString("N0") + " triangles), " +
            Path.GetFileName(written.ModelMtlPath) + ", " + written.ImageCount.ToString("N0") + " texture image(s), " +
            Path.GetFileName(written.CollisionPath) + " (" + collision + ") and " + Path.GetFileName(written.ReportPath) + " at day phase " +
            written.TimeOfDay.ToString(CultureInfo.InvariantCulture) + ".";
    }

    static string SceneSuccessLine(DqixMapGeometryExport.Result written)
    {
        return "Exported scene " + Path.GetFileName(written.GltfPath) + " (" + written.SceneNodes.ToString("N0") + " nodes, " +
            written.SceneMeshes.ToString("N0") + " meshes, " + written.SceneMaterials.ToString("N0") + " materials, " + written.SceneImages.ToString("N0") + " textures), " +
            written.SceneCollisionNodes.ToString("N0") + " collision node(s), " + written.SceneMissingMarkers.ToString("N0") + " missing marker(s) in " +
            Path.GetFileName(written.SceneReportPath) + " at day phase " + written.TimeOfDay.ToString(CultureInfo.InvariantCulture) + ".";
    }

    public DqixMapGeometryExport.Result ExportSceneTo(string folder)
    {
        if (String.IsNullOrEmpty(area)) throw new InvalidOperationException("Pick a map first.");
        if (SceneAction == null && ScenePhaseAction == null) throw new InvalidOperationException("Map scene export is not wired.");
        int? timeOfDay = SelectedTimeOfDay;
        DqixMapGeometryExport.Result written;
        try { written = ScenePhaseAction != null ? ScenePhaseAction(area, folder, timeOfDay) : SceneAction(area, folder); }
        catch (Exception error) { status.Text = error.Message; throw; }
        status.Text = SceneSuccessLine(written);
        return written;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            try { exportCancel.Cancel(); } catch (ObjectDisposedException) { }
            if (cancel != null) { try { cancel.Cancel(); } catch (ObjectDisposedException) { } cancel = null; }
            CancelRender();
            lock (gpuRenderGate)
            {
                if (gpuViewport != null) { gpuViewport.Dispose(); gpuViewport = null; }
            }
            ClearTextureVersionSelector();
            if (!String.IsNullOrEmpty(area)) DqixAreaScenes.ClearExportTextureChoices(area);
            textureChoicesByArea.Clear();
            settle.Stop(); settle.Dispose();
            if (image != null) { image.Dispose(); image = null; }
            foreach (var s in resident.Values) { try { s.Dispose(); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
            resident.Clear(); residentKeys.Clear(); recent.Clear();
            scene = null;
        }
        base.Dispose(disposing);
    }

    async void GuardScene()
    {
        if (exportRunning) return;
        if (String.IsNullOrEmpty(area)) { Forms.MessageBox.Show(this, "Pick a map first.", "Export glTF scene", Forms.MessageBoxButtons.OK, Forms.MessageBoxIcon.Warning); return; }
        if (!HasSceneAction) { Forms.MessageBox.Show(this, "Map scene export is not wired.", "Export glTF scene", Forms.MessageBoxButtons.OK, Forms.MessageBoxIcon.Warning); return; }
        using (Forms.FolderBrowserDialog dialog = new Forms.FolderBrowserDialog())
        {
            dialog.Description = "Choose an empty folder for the glTF scene.";
            if (dialog.ShowDialog(this) != Forms.DialogResult.OK) return;
            try { await ExportSceneToAsync(dialog.SelectedPath); }
            catch (OperationCanceledException) { }
            catch (Exception error) { Forms.MessageBox.Show(this, error.Message, "Export glTF scene", Forms.MessageBoxButtons.OK, Forms.MessageBoxIcon.Warning); }
        }
    }

    async void GuardGeometry()
    {
        if (exportRunning) return;
        if (String.IsNullOrEmpty(area)) { Forms.MessageBox.Show(this, "Pick a map first.", "Export map geometry", Forms.MessageBoxButtons.OK, Forms.MessageBoxIcon.Warning); return; }
        if (!HasGeometryAction) { Forms.MessageBox.Show(this, "Map geometry export is not wired.", "Export map geometry", Forms.MessageBoxButtons.OK, Forms.MessageBoxIcon.Warning); return; }
        using (Forms.FolderBrowserDialog dialog = new Forms.FolderBrowserDialog())
        {
            dialog.Description = "Choose an empty folder for the map geometry.";
            if (dialog.ShowDialog(this) != Forms.DialogResult.OK) return;
            try { await ExportGeometryToAsync(dialog.SelectedPath); }
            catch (OperationCanceledException) { }
            catch (Exception error) { Forms.MessageBox.Show(this, error.Message, "Export map geometry", Forms.MessageBoxButtons.OK, Forms.MessageBoxIcon.Warning); }
        }
    }

    void Guard()
    {
        using (Forms.FolderBrowserDialog dialog = new Forms.FolderBrowserDialog())
        {
            dialog.Description = "Choose where to write the map image.";
            if (dialog.ShowDialog(this) != Forms.DialogResult.OK) return;
            try { Export(dialog.SelectedPath); }
            catch (Exception error) { Forms.MessageBox.Show(this, error.Message, "Export map image", Forms.MessageBoxButtons.OK, Forms.MessageBoxIcon.Warning); }
        }
    }
}
