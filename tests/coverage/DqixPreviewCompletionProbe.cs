// Real-ROM preview-completion probe for the 13,605 non-gap ledger rows with preview=no.
// Reads each selected inventory occurrence through the production resource session/materializer,
// calls the existing production readers/renderers, verifies every pass artifact (PNG decode and
// hash or reader parse/hash), and writes a supplemental preview manifest CSV for the ledger.
// Rows whose family has no product preview surface keep a named refusal reason.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Dqix.Working;

namespace Dqix.Agent2
{
    public static class DqixPreviewCompletionProbe
    {
        sealed class LedgerRow
        {
            public string ResourceId, ContentSha256, OriginalPath, Family, Format, NonGap, Preview;
        }
        sealed class Target
        {
            public int Index;
            public DqixInventoryRow Entry;
            public string ExistingReason;
            public string Status = "refused", Reason = "", Kind = "", OutputSha = "", Scope = ScopeFullRow;
            public int Outputs;
            public long ElapsedMs;
            public string OutputFile = "";
            public string OutputPath = "", PixelState = "", PreviewState = "";
            public int NonBackgroundPixels, ImageWidth, ImageHeight;
            public string UnitKind = "", UnitId = "", ChildResourceIds = "";
            public string RetainRoot = "", RetainBaseDir = "";
        }
        static readonly string InventorySha = "8710c8d0ee172043070d80c004b3b2e258585bb5d1572e9b41c48a00b1a360ee";
        // Proof scopes separate what a pass actually proves. A flat-shaded visible-geometry render is not
        // a full_row material/texture proof; a BCFG clip-name table is partial; intentionally invisible
        // content gets its own named refusal. Verified material binding, animation playback and actual GUI
        // opening are not claimed by this probe.
        const string ScopeFullRow = "full_row";
        const string ScopeVisibleGeometry = "visible_geometry";
        const string ScopePartial = "partial";
        const string ScopeNone = "none";
        // Bounds for the shared texture-member sibling cache: entries and total bytes. The cache is
        // cleared when either bound is reached, so a walk over the full inventory stays memory-bounded.
        const int SiblingCacheLimit = 8;
        const long SiblingCacheByteLimit = 32L * 1024L * 1024L;

        public static int CountVisiblePixels(DqixModelFrame frame)
        {
            if (frame == null || frame.Pixels == null) return 0;
            int visible = 0;
            for (int i = 0; i + 3 < frame.Pixels.Length; i += 4)
            {
                if (frame.Pixels[i] != (byte)frame.BackgroundB || frame.Pixels[i + 1] != (byte)frame.BackgroundG ||
                    frame.Pixels[i + 2] != (byte)frame.BackgroundR) visible++;
            }
            return visible;
        }

        public static bool IsVisibleGeometryFrame(DqixModelFrame frame, out int visiblePixels)
        {
            visiblePixels = CountVisiblePixels(frame);
            return frame != null && frame.HasVisibleGeometry && visiblePixels > 0;
        }

        public static void ClassifyModelGeometry(DqixModelFrame frame, int triangles, out bool pass, out string kind, out string scope, out string reason)
        {
            int visiblePixels;
            pass = IsVisibleGeometryFrame(frame, out visiblePixels);
            if (pass)
            {
                kind = "native-nsbmd-geometry-visible-flat-render";
                scope = ScopeVisibleGeometry;
                reason = "";
                return;
            }
            kind = "model-geometry-intentionally-invisible";
            scope = ScopeNone;
            reason = "native NSBMD geometry rendered no visible pixels (degenerate triangle, zero-area or fully hidden geometry); a background-only image is not a visible geometry pass";
        }

        // Geometry-only proof: flat-shaded native NSBMD geometry rendered at 96 x 96. A pass requires
        // both frame.HasVisibleGeometry and visible pixels; it never claims material binding, animation
        // playback or GUI opening.
        public static bool ProbeModelGeometry(byte[] bytes, string path, string tempDir, out string kind, out string scope, out string reason, out int outputs, out string outputSha)
        {
            byte[] modelBytes = bytes;
            if (modelBytes.Length >= 4 && modelBytes[0] == 0x10)
            {
                try { modelBytes = DqixLzDecompressor.DecompressLz10(modelBytes); } catch { modelBytes = bytes; }
            }
            DqixNsbmdModel model = DqixNsbmd.Read(modelBytes, path);
            List<DqixModelPart> parts = new List<DqixModelPart>();
            int triangles = 0;
            foreach (DqixNsbmdShape shape in model.Shapes)
            {
                if (shape == null || shape.Positions.Count == 0 || shape.Triangles.Count < 3) continue;
                DqixModelPart part = new DqixModelPart();
                part.ModelName = model.ModelName ?? "";
                part.MaterialName = "shape" + shape.Index.ToString(CultureInfo.InvariantCulture);
                part.MaterialIndex = shape.MaterialIndex;
                part.Disposition = "native-geometry";
                part.HasFlatColor = true; part.NativeAlpha = 31; part.DoubleSided = true;
                part.FlatR = (byte)(90 + (shape.Index * 61) % 140);
                part.FlatG = (byte)(120 + (shape.Index * 97) % 110);
                part.FlatB = (byte)(150 + (shape.Index * 37) % 100);
                foreach (float[] p in shape.Positions) part.Positions.Add(new System.Windows.Media.Media3D.Point3D(p[0], p[1], p[2]));
                part.Indices.AddRange(shape.Triangles);
                parts.Add(part);
                triangles += shape.Triangles.Count / 3;
            }
            if (parts.Count == 0)
            {
                kind = "model-geometry-intentionally-invisible";
                scope = ScopeNone;
                reason = "native NSBMD geometry holds no triangles to render; zero-geometry NSBMD content is not a visible geometry pass";
                outputs = 0; outputSha = "";
                return false;
            }
            System.Windows.Media.Media3D.Point3D center; double radius;
            DqixModelCameraBounds.Fit(parts, out center, out radius);
            DqixModelCamera camera = new DqixModelCamera();
            camera.Center = center; camera.Radius = radius; camera.Distance = radius * 2.8; camera.Yaw = 0.6; camera.Pitch = 0.2;
            DqixModelRasterOptions options = new DqixModelRasterOptions { DrawTextured = false, TwoSided = true, HonorDoubleSided = true, Sampling = DqixModelSampling.Nearest, Supersample = 1, BackgroundR = 28, BackgroundG = 32, BackgroundB = 42 };
            DqixModelFrame frame = new DqixModelFrame(96, 96, 28, 32, 42);
            DqixModelRasterizer.Render(frame, camera, parts, null, options, CancellationToken.None);
            bool visiblePass;
            ClassifyModelGeometry(frame, triangles, out visiblePass, out kind, out scope, out reason);
            if (!visiblePass)
            {
                outputs = 0; outputSha = "";
                return false;
            }
            string png = Path.Combine(tempDir, "model.png");
            int pngOutputs;
            using (Bitmap bitmap = frame.ToBitmap()) SaveBitmapAndHash(new Bitmap(bitmap), png, out outputSha, out pngOutputs);
            outputs = triangles;
            return true;
        }

        static string Hash(byte[] bytes)
        {
            using (SHA256 sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes ?? new byte[0])).Replace("-", "").ToLowerInvariant();
        }
        static string HashFile(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }
        static string Csv(string value)
        {
            value = value ?? "";
            if (value.IndexOfAny(new char[] { ',', '"', '\r', '\n' }) < 0) return value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
        static List<string[]> ReadCsv(string path)
        {
            string text = File.ReadAllText(path, Encoding.UTF8);
            if (text.Length > 0 && text[0] == '\uFEFF') text = text.Substring(1);
            List<string[]> rows = new List<string[]>();
            List<string> fields = new List<string>();
            StringBuilder cell = new StringBuilder();
            bool quoted = false;
            int i = 0;
            while (i < text.Length)
            {
                char c = text[i++];
                if (quoted)
                {
                    if (c == '"')
                    {
                        if (i < text.Length && text[i] == '"') { cell.Append('"'); i++; }
                        else quoted = false;
                    }
                    else cell.Append(c);
                }
                else if (c == '"' && cell.Length == 0) quoted = true;
                else if (c == ',') { fields.Add(cell.ToString()); cell.Length = 0; }
                else if (c == '\r') { }
                else if (c == '\n')
                {
                    fields.Add(cell.ToString()); cell.Length = 0;
                    if (fields.Count > 1 || fields[0].Length > 0) rows.Add(fields.ToArray());
                    fields.Clear();
                }
                else cell.Append(c);
            }
            if (cell.Length > 0 || fields.Count > 0)
            {
                fields.Add(cell.ToString());
                if (fields.Count > 1 || fields[0].Length > 0) rows.Add(fields.ToArray());
            }
            return rows;
        }
        static Dictionary<string, string> HeaderMap(string[] header)
        {
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < header.Length; i++) map[header[i] = header[i].Trim()] = i.ToString(CultureInfo.InvariantCulture);
            return map;
        }
        static string Field(string[] row, Dictionary<string, string> header, string name)
        {
            string at;
            if (!header.TryGetValue(name, out at)) return "";
            int index = Int32.Parse(at, CultureInfo.InvariantCulture);
            return index < row.Length ? row[index] ?? "" : "";
        }
        static byte[] ReadRowBytes(DqixResourceSession session, DqixInventoryRow row)
        {
            if (row.Size <= 0) return new byte[0];
            if (row.Size > 64L * 1024L * 1024L) throw new InvalidDataException("row is above the 64 MiB preview limit");
            MemoryStream collected = new MemoryStream((int)Math.Min(row.Size, 4L * 1024L * 1024L));
            long position = 0;
            while (position < row.Size)
            {
                int want = (int)Math.Min(1048576L, row.Size - position);
                byte[] chunk = session.ReadRange(row.ResourceId, position, want);
                if (chunk == null || chunk.Length == 0) throw new InvalidDataException("resource read returned no bytes at offset " + position);
                collected.Write(chunk, 0, chunk.Length);
                position += chunk.Length;
            }
            return collected.ToArray();
        }
        static byte[] ReadMaterialized(DqixResourceSession session, DqixInventoryRow row, string workspace, string stage, out string materializedSha)
        {
            string staged = DqixAllFilesStore.MaterializeRow(session, row, workspace, stage);
            try
            {
                byte[] bytes = File.ReadAllBytes(staged);
                materializedSha = Hash(bytes);
                if (bytes.LongLength != row.Size || !String.Equals(materializedSha, (row.SHA256 ?? "").ToLowerInvariant(), StringComparison.Ordinal))
                    throw new InvalidDataException("materialized bytes differ from inventory size/SHA-256 for " + row.ResourceId);
                return bytes;
            }
            finally { try { if (File.Exists(staged)) File.Delete(staged); } catch { } }
        }
        static string ExtractExtension(string path)
        {
            string leaf = (path ?? "").Replace('\\', '/');
            int bang = leaf.LastIndexOf('!');
            if (bang >= 0) leaf = leaf.Substring(bang + 1);
            int slash = leaf.LastIndexOf('/');
            if (slash >= 0) leaf = leaf.Substring(slash + 1);
            int dot = leaf.LastIndexOf('.');
            return dot < 0 ? "" : leaf.Substring(dot).ToLowerInvariant();
        }
        static string Leaf(string path)
        {
            string leaf = (path ?? "").Replace('\\', '/');
            int bang = leaf.LastIndexOf('!');
            if (bang >= 0) leaf = leaf.Substring(bang + 1);
            int slash = leaf.LastIndexOf('/');
            return slash < 0 ? leaf : leaf.Substring(slash + 1);
        }
        static int TdataSection(DqixInventoryRow row)
        {
            string path = (row.OriginalPath ?? "").Replace('\\', '/').ToLowerInvariant();
            string leaf = Leaf(path);
            if (!path.Contains("tdata.gp2!tdata_") || !path.Contains(".pac!") || !path.EndsWith(".bin") || leaf.Length != 8) return -1;
            int section;
            return Int32.TryParse(leaf.Substring(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out section) && section >= 0 && section <= 16 ? section : -1;
        }
        static bool IsImageOrNcer(string name)
        {
            string ext = ExtractExtension(name);
            return ext == ".bncg" || ext == ".bncl" || ext == ".bnsc" || ext == ".ncgr" || ext == ".nclr" || ext == ".ncer";
        }
        static string ViewerTarget(DqixInventoryRow row)
        {
            string fam = row.ResourceCategory ?? "";
            string fmt = (row.DetectedFormat ?? "").Trim().ToUpperInvariant();
            if (fam == "text") return "Text";
            if (fam == "animation") return "Animations";
            if (fam == "model") return "Models";
            if (fam == "package") return "Packages";
            if (fam == "texture") return "Textures";
            if (fam == "texture-member") return fmt == "BCFG" ? "BCFG packages" : "Textures";
            if (fam == "map") return "Maps";
            if (fam == "cell" || fam == "cell-animation") return "Cell";
            if (fam == "data-table") return "Data tables";
            if (fam == "sound-defines") return "Sound defines";
            if (fam == "movie") return "Movies";
            if (fam == "audio") return "Audio";
            if (fam == "rom-region") return "Generic inspector";
            if (fam == "unknown" && DqixAllFilesRoute.GameFontBank(row).Length > 0) return "Game fonts";
            if (fam == "unknown" || fam == "code" || fam == "minimap-manifest") return "Generic inspector";
            return "none";
        }
        static string CheckPngAndHash(string path)
        {
            if (!File.Exists(path)) throw new InvalidDataException("preview produced no PNG");
            using (Bitmap image = new Bitmap(path))
            {
                if (image.Width <= 0 || image.Height <= 0) throw new InvalidDataException("preview PNG has invalid dimensions");
            }
            FileInfo info = new FileInfo(path);
            if (info.Length == 0) throw new InvalidDataException("preview PNG is empty");
            return HashFile(path);
        }
        static void SaveBitmapAndHash(Bitmap bitmap, string path, out string sha, out int outputs)
        {
            if (bitmap == null) throw new InvalidDataException("preview render produced no bitmap");
            using (bitmap)
            {
                bitmap.Save(path, ImageFormat.Png);
            }
            using (Bitmap reload = new Bitmap(path))
            {
                if (reload.Width <= 0 || reload.Height <= 0) throw new InvalidDataException("preview PNG reload failed");
            }
            sha = HashFile(path);
            outputs = 1;
        }

        static string CheckPngAndHash(Target target, string path)
        {
            string sha = CheckPngAndHash(path);
            if (target != null) target.OutputFile = path;
            return sha;
        }
        static void ReadPngPixels(string path, out string pixelState, out int width, out int height, out int nonBackgroundPixels)
        {
            pixelState = "not_png"; width = 0; height = 0; nonBackgroundPixels = 0;
            if (String.IsNullOrEmpty(path) || !File.Exists(path)) return;
            byte[] signature = new byte[8];
            try { using (FileStream stream = File.OpenRead(path)) { if (stream.Read(signature, 0, 8) != 8) return; } }
            catch { return; }
            byte[] png = new byte[] { 0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a };
            for (int i = 0; i < png.Length; i++) if (signature[i] != png[i]) return;
            try
            {
                using (Bitmap bitmap = new Bitmap(path))
                {
                    width = bitmap.Width; height = bitmap.Height;
                    if (width <= 0 || height <= 0) { width = 0; height = 0; return; }
                    BitmapData data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                    try
                    {
                        int stride = data.Stride;
                        byte[] buffer = new byte[stride * height];
                        Marshal.Copy(data.Scan0, buffer, 0, buffer.Length);
                        bool allTransparent = true, sameRgb = true;
                        int firstR = -1, firstG = -1, firstB = -1, nonBackground = 0;
                        for (int y = 0; y < height; y++)
                        {
                            int rowOffset = y * stride;
                            for (int x = 0; x < width; x++)
                            {
                                int o = rowOffset + x * 4;
                                int b = buffer[o], g = buffer[o + 1], r = buffer[o + 2], a = buffer[o + 3];
                                if (a != 0) allTransparent = false;
                                if (firstR < 0) { firstR = r; firstG = g; firstB = b; }
                                else if (r != firstR || g != firstG || b != firstB) sameRgb = false;
                                if (a != 0 && !(r == 28 && g == 32 && b == 42)) nonBackground++;
                            }
                        }
                        if (allTransparent) { pixelState = "blank_transparent"; nonBackgroundPixels = 0; }
                        else if (sameRgb) { pixelState = "blank_flat_colour"; nonBackgroundPixels = 0; }
                        else { pixelState = "rendered"; nonBackgroundPixels = nonBackground; }
                    }
                    finally { bitmap.UnlockBits(data); }
                }
            }
            catch { pixelState = "not_png"; width = 0; height = 0; nonBackgroundPixels = 0; }
        }
        public static string ClassifyPreviewPng(string path, out string pixelState, out int width, out int height, out int nonBackgroundPixels)
        {
            ReadPngPixels(path, out pixelState, out width, out height, out nonBackgroundPixels);
            return PreviewStateFor(pixelState, "", ScopeFullRow);
        }
        public static string ClassifyPreviewPng(string path, string kind, string scope, out string pixelState, out int width, out int height, out int nonBackgroundPixels)
        {
            ReadPngPixels(path, out pixelState, out width, out height, out nonBackgroundPixels);
            return PreviewStateFor(pixelState, kind ?? "", scope ?? "");
        }
        public static string PreviewStateFor(string pixelState, string kind, string scope)
        {
            kind = kind ?? ""; scope = scope ?? "";
            if (pixelState == "blank_transparent" || pixelState == "blank_flat_colour") return "blank_png";
            if (pixelState == "not_png")
            {
                if (scope == ScopePartial || kind == "bcfg-clip-name-table-partial") return "reader_partial";
                return "reader_only";
            }
            if (scope == ScopePartial || kind == "bcfg-clip-name-table-partial") return "reader_partial";
            if (scope == ScopeVisibleGeometry || kind == "native-nsbmd-geometry-visible-flat-render" || kind == "native-nsbmd-geometry-render")
                return "geometry_only_flat_shaded";
            // No branch in this probe records a verified material/texture binding manifest.
            // A rendered bitmap therefore proves visible geometry/bitmap rendering only,
            // never rendered_textured; textured rendering stays unproved here.
            return "rendered_visible_geometry";
        }
        static string RefusedPreviewState(string kind, string reason)
        {
            reason = reason ?? "";
            if (reason.Contains("holds no triangles") || reason.Contains("rendered no visible pixels")) return "empty_geometry";
            return "refused_named";
        }
        static string MapAreaId(string path)
        {
            string area = (path ?? "").Replace('\\', '/');
            int bang = area.IndexOf('!');
            if (bang >= 0) area = area.Substring(0, bang);
            area = area.Replace("data/data/map/", "");
            if (area.EndsWith(".ambl", StringComparison.OrdinalIgnoreCase)) area = area.Substring(0, area.Length - 5);
            else if (area.EndsWith(".amdj", StringComparison.OrdinalIgnoreCase)) area = area.Substring(0, area.Length - 5);
            return area;
        }
        static Dictionary<string, List<string>> BuildMapAreaChildren(Dqix.Working.DqixUniversalInventory inventory)
        {
            Dictionary<string, List<string>> children = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (DqixInventoryRow row in inventory.Entries)
            {
                string p = (row.OriginalPath ?? "").Replace('\\', '/');
                if (!p.StartsWith("data/data/map/", StringComparison.OrdinalIgnoreCase)) continue;
                string area = MapAreaId(p);
                if (area.Length == 0 || String.IsNullOrEmpty(row.ResourceId)) continue;
                List<string> list;
                if (!children.TryGetValue(area, out list)) { list = new List<string>(); children[area] = list; }
                list.Add(row.ResourceId);
            }
            foreach (List<string> list in children.Values) { list.Sort(StringComparer.Ordinal); }
            return children;
        }
        static void SetMapUnit(Target target, Dictionary<string, List<string>> mapChildren)
        {
            string area = MapAreaId(target.Entry.OriginalPath);
            target.UnitKind = "assembled_area";
            target.UnitId = area;
            List<string> ids;
            if (area.Length > 0 && mapChildren.TryGetValue(area, out ids) && ids.Count > 0)
                target.ChildResourceIds = String.Join(";", ids.ToArray());
            else target.ChildResourceIds = target.Entry.ResourceId ?? "";
        }
        static string RelativePathFrom(string baseDir, string fullPath)
        {
            string b = Path.GetFullPath(baseDir).Replace('\\', '/').TrimEnd('/');
            string f = Path.GetFullPath(fullPath).Replace('\\', '/');
            string bRoot = Path.GetPathRoot(b) ?? "";
            string fRoot = Path.GetPathRoot(f) ?? "";
            if (!String.Equals(bRoot, fRoot, StringComparison.OrdinalIgnoreCase)) return f;
            string[] bParts = b.Split('/'); string[] fParts = f.Split('/');
            int common = 0;
            while (common < bParts.Length && common < fParts.Length && String.Equals(bParts[common], fParts[common], StringComparison.OrdinalIgnoreCase)) common++;
            List<string> parts = new List<string>();
            for (int i = common; i < bParts.Length; i++) if (bParts[i].Length > 0) parts.Add("..");
            for (int i = common; i < fParts.Length; i++) parts.Add(fParts[i]);
            return String.Join("/", parts.ToArray());
        }
        static string RetainOutput(Target target, string sourcePath)
        {
            if (String.IsNullOrEmpty(target.RetainRoot) || String.IsNullOrEmpty(sourcePath) || !File.Exists(sourcePath)) return "";
            try
            {
                string extension = Path.GetExtension(sourcePath) ?? "";
                if (extension.Length > 16 || extension.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) extension = "";
                string leaf = "p" + target.Index.ToString("D5", CultureInfo.InvariantCulture) + "-" +
                    Hash(Encoding.UTF8.GetBytes(target.Entry.ResourceId ?? "")).Substring(0, 12) + extension.ToLowerInvariant();
                Directory.CreateDirectory(target.RetainRoot);
                string destination = Path.Combine(target.RetainRoot, leaf);
                File.Copy(sourcePath, destination, true);
                return RelativePathFrom(target.RetainBaseDir, destination);
            }
            catch { return ""; }
        }
        static void FinalizeTarget(Target target)
        {
            target.PixelState = "not_png";
            target.NonBackgroundPixels = 0; target.ImageWidth = 0; target.ImageHeight = 0; target.OutputPath = "";
            if (target.Status == "pass")
            {
                if (!String.IsNullOrEmpty(target.OutputFile) && File.Exists(target.OutputFile))
                {
                    string pixelState; int width, height, nonBackground;
                    string previewState = ClassifyPreviewPng(target.OutputFile, target.Kind, target.Scope, out pixelState, out width, out height, out nonBackground);
                    target.PixelState = pixelState; target.ImageWidth = width; target.ImageHeight = height; target.NonBackgroundPixels = nonBackground;
                    target.PreviewState = previewState;
                    if (pixelState == "blank_transparent" || pixelState == "blank_flat_colour")
                    {
                        target.Status = "refused";
                        target.Reason = pixelState == "blank_transparent"
                            ? "blank PNG: decoded pixels are all transparent (alpha 0 over the whole image) where content is expected"
                            : "blank PNG: one flat colour covers the whole image where content is expected";
                        target.Outputs = 0; target.OutputSha = ""; target.PreviewState = "blank_png";
                    }
                }
                else
                {
                    target.PixelState = "not_png";
                    target.PreviewState = PreviewStateFor("not_png", target.Kind, target.Scope);
                }
            }
            else
            {
                target.PreviewState = RefusedPreviewState(target.Kind, target.Reason);
            }
            if ((target.Status == "pass" || target.PreviewState == "blank_png") && !String.IsNullOrEmpty(target.OutputFile) && File.Exists(target.OutputFile))
                target.OutputPath = RetainOutput(target, target.OutputFile);
        }
        static void EnsurePreviewDefaults(Target target)
        {
            if (String.IsNullOrEmpty(target.PixelState)) target.PixelState = "not_png";
            if (String.IsNullOrEmpty(target.PreviewState))
                target.PreviewState = target.Status == "pass" ? PreviewStateFor(target.PixelState, target.Kind, target.Scope) : RefusedPreviewState(target.Kind, target.Reason);
        }

        sealed class NcgrCandidate { public DqixTextureMemberSource Source; public DqixGraphics.Tiles Tiles; public string Error = ""; }
        sealed class NclrCandidate { public DqixTextureMemberSource Source; public DqixGraphics.NitroPalette Palette; public string Error = ""; }
        sealed class NcerCandidate { public DqixTextureMemberSource Source; public DqixNitroResource Bank; public string Error = ""; }
        static string ExtensionOfName(string name)
        {
            string leaf = Leaf(name);
            int dot = leaf.LastIndexOf('.');
            return dot < 0 ? "" : leaf.Substring(dot).ToLowerInvariant();
        }
        static string NcerNcgrEdge(NcerCandidate ncer, NcgrCandidate ncgr)
        {
            if (ncer.Error.Length > 0) return ncer.Error;
            if (ncgr.Error.Length > 0) return ncgr.Error;
            DqixGraphics.Tiles tiles = ncgr.Tiles;
            DqixNitroResource bank = ncer.Bank;
            if (!bank.IsCell || !bank.CellsDecoded || bank.Cells.Count == 0 || bank.Cells.Count != bank.CellCount)
                return "NCER cell bank is not fully decoded (cells " + bank.Cells.Count + "/" + bank.CellCount + ").";
            if (tiles.Linear) return "NCGR is linear.";
            if (tiles.VramTransfer) return "NCGR is VRAM-transfer.";
            if (tiles.Bits != 4 && tiles.Bits != 8) return "NCGR bit depth is not supported.";
            if (tiles.Count <= 0) return "NCGR holds no tiles.";
            int expectedMapping = (bank.MappingMode << 20) | 0x10;
            if (tiles.Mapping != (uint)expectedMapping)
                return "NCER mapping mode " + bank.MappingMode + " differs from NCGR OBJ mapping 0x" + tiles.Mapping.ToString("x") + ".";
            int tileUnit = 1 << bank.MappingMode;
            bool[] covered = new bool[tiles.Count];
            foreach (DqixNitroCellEntry cell in bank.Cells)
            {
                if (!cell.Valid) return "NCER cell " + cell.Index + " is invalid: " + cell.Reason;
                foreach (DqixNitroCellObject obj in cell.Objects)
                {
                    if (obj.Unsupported != null) return "NCER cell " + cell.Index + " uses unsupported " + obj.Unsupported + ".";
                    if (obj.Width <= 0 || obj.Height <= 0 || obj.Width % 8 != 0 || obj.Height % 8 != 0)
                        return "NCER cell " + cell.Index + " object has non-8x8-aligned bounds.";
                    int cols = obj.Width / 8, rows = obj.Height / 8;
                    int baseTile = obj.TileIndex * tileUnit;
                    int maxTile = baseTile + (rows - 1) * cols + (cols - 1);
                    if (baseTile < 0 || maxTile >= tiles.Count)
                        return "NCER cell " + cell.Index + " object references tile " + maxTile + ", outside " + tiles.Count + " NCGR tile(s).";
                    for (int y = 0; y < rows; y++)
                        for (int x = 0; x < cols; x++)
                            covered[baseTile + y * cols + x] = true;
                }
            }
            int coveredCount = 0;
            for (int i = 0; i < covered.Length; i++) if (covered[i]) coveredCount++;
            if (coveredCount != tiles.Count)
                return "NCER cells reference " + coveredCount + " of " + tiles.Count + " NCGR tiles.";
            return "";
        }
        static string NcerNclrEdge(NcerCandidate ncer, NclrCandidate nclr)
        {
            if (ncer.Error.Length > 0) return ncer.Error;
            if (nclr.Error.Length > 0) return nclr.Error;
            DqixGraphics.NitroPalette palette = nclr.Palette;
            if (palette.Bits != 4 && palette.Bits != 8) return "NCLR bit depth is not supported.";
            DqixNitroResource bank = ncer.Bank;
            if (!bank.IsCell || !bank.CellsDecoded || bank.Cells.Count == 0 || bank.Cells.Count != bank.CellCount)
                return "NCER cell bank is not fully decoded.";
            foreach (DqixNitroCellEntry cell in bank.Cells)
            {
                if (!cell.Valid) return "NCER cell is invalid.";
                foreach (DqixNitroCellObject obj in cell.Objects)
                {
                    if (palette.Bits == 8)
                    {
                        if (obj.PaletteBank != 0) return "NCER names palette bank " + obj.PaletteBank + " for an 8bpp NCLR.";
                        if (Array.IndexOf(palette.Banks, 0) < 0) return "NCLR does not hold bank 0.";
                    }
                    else if (Array.IndexOf(palette.Banks, obj.PaletteBank) < 0)
                        return "NCLR does not hold palette bank " + obj.PaletteBank + ".";
                }
            }
            return "";
        }
        static int CountPerfectMatchings(bool[,] fit, int n, int row, bool[] used, int[] current, int[] first, ref bool firstSet)
        {
            if (row == n)
            {
                if (!firstSet)
                {
                    firstSet = true;
                    for (int i = 0; i < n; i++) first[i] = current[i];
                }
                return 1;
            }
            int count = 0;
            for (int col = 0; col < n; col++)
            {
                if (!fit[row, col] || used[col]) continue;
                used[col] = true; current[row] = col;
                count += CountPerfectMatchings(fit, n, row + 1, used, current, first, ref firstSet);
                used[col] = false;
                if (count > 1) break;
            }
            return count;
        }
        // Resolve a strict one-each NCGR/NCLR/NCER companion set only when the structural matching
        // is unique (full NCER->NCGR tile coverage and valid NCER->NCLR palette banks). If it is not
        // unique, pass the original siblings through so TryExportNcgr keeps its named refusal.
        static List<DqixTextureMemberSource> ResolveNcgrSiblings(DqixTextureMemberSource target, List<DqixTextureMemberSource> siblings)
        {
            try
            {
                List<DqixTextureMemberSource> pool = new List<DqixTextureMemberSource>();
                pool.Add(target);
                if (siblings != null) pool.AddRange(siblings);
                List<NcgrCandidate> ncgr = new List<NcgrCandidate>();
                List<NclrCandidate> nclr = new List<NclrCandidate>();
                List<NcerCandidate> ncer = new List<NcerCandidate>();
                foreach (DqixTextureMemberSource source in pool)
                {
                    string ext = ExtensionOfName(source.Name);
                    if (ext == ".ncgr")
                    {
                        NcgrCandidate c = new NcgrCandidate(); c.Source = source;
                        try { c.Tiles = DqixGraphics.ReadNcgr(source.Data); } catch (Exception e) { c.Error = e.Message; }
                        ncgr.Add(c);
                    }
                    else if (ext == ".nclr")
                    {
                        NclrCandidate c = new NclrCandidate(); c.Source = source;
                        try { c.Palette = DqixGraphics.ReadNclr(source.Data); } catch (Exception e) { c.Error = e.Message; }
                        nclr.Add(c);
                    }
                    else if (ext == ".ncer")
                    {
                        NcerCandidate c = new NcerCandidate(); c.Source = source;
                        try { c.Bank = DqixNitroResource.Read(source.Data, source.Name); } catch (Exception e) { c.Error = e.Message; }
                        ncer.Add(c);
                    }
                }
                int n = ncgr.Count;
                if (n <= 1 || n != nclr.Count || n != ncer.Count || n > 6) return siblings;
                ncgr.Sort((a, b) => String.Compare(Leaf(a.Source.Name), Leaf(b.Source.Name), StringComparison.OrdinalIgnoreCase));
                nclr.Sort((a, b) => String.Compare(Leaf(a.Source.Name), Leaf(b.Source.Name), StringComparison.OrdinalIgnoreCase));
                ncer.Sort((a, b) => String.Compare(Leaf(a.Source.Name), Leaf(b.Source.Name), StringComparison.OrdinalIgnoreCase));
                int targetIndex = -1;
                for (int i = 0; i < n; i++)
                    if (String.Equals(Leaf(ncgr[i].Source.Name), Leaf(target.Name), StringComparison.OrdinalIgnoreCase)) targetIndex = i;
                if (targetIndex < 0) return siblings;
                bool[,] fitG = new bool[n, n];
                bool[,] fitP = new bool[n, n];
                for (int i = 0; i < n; i++)
                    for (int j = 0; j < n; j++)
                    {
                        fitG[i, j] = NcerNcgrEdge(ncer[i], ncgr[j]).Length == 0;
                        fitP[i, j] = NcerNclrEdge(ncer[i], nclr[j]).Length == 0;
                    }
                bool firstGSet = false, firstPSet = false;
                int[] firstG = new int[n], firstP = new int[n];
                int countG = CountPerfectMatchings(fitG, n, 0, new bool[n], new int[n], firstG, ref firstGSet);
                int countP = CountPerfectMatchings(fitP, n, 0, new bool[n], new int[n], firstP, ref firstPSet);
                if (countG != 1 || countP != 1) return siblings;
                int matchedNcer = -1;
                for (int i = 0; i < n; i++) if (firstG[i] == targetIndex) matchedNcer = i;
                if (matchedNcer < 0) return siblings;
                int matchedNclr = firstP[matchedNcer];
                if (matchedNclr < 0 || matchedNclr >= n) return siblings;
                List<DqixTextureMemberSource> resolved = new List<DqixTextureMemberSource>();
                resolved.Add(nclr[matchedNclr].Source);
                resolved.Add(ncer[matchedNcer].Source);
                return resolved;
            }
            catch { return siblings; }
        }
        static void TryTextureMember(Target target, byte[] bytes, List<DqixTextureMemberSource> siblings, string tempDir, ref string outPng)
        {
            string ext = ExtractExtension(target.Entry.OriginalPath);
            string path = target.Entry.OriginalPath;
            string failReason = "";
            if (ext == ".bcfg")
            {
                byte[] decoded = bytes;
                if (bytes.Length >= 4 && bytes[0] == 0x10)
                {
                    try { decoded = DqixLzDecompressor.DecompressLz10(bytes); } catch { decoded = bytes; }
                }
                DqixBcfgPreview bcfg = DqixBcfgPreview.Read(decoded, path);
                if (bcfg.Status != "ok") { failReason = bcfg.Reason; }
                else
                {
                    string png = Path.Combine(tempDir, "preview.png");
                    using (Bitmap bitmap = bcfg.RenderTableBitmap(960, 540, DqixBcfgPreviewPanel.MaxRows))
                    using (Bitmap copy = new Bitmap(bitmap)) copy.Save(png, ImageFormat.Png);
                    target.Status = "pass"; target.Reason = ""; target.Kind = "bcfg-clip-name-table-partial"; target.Scope = ScopePartial;
                    target.Outputs = bcfg.Rows.Count; target.OutputSha = CheckPngAndHash(target, png);
                    return;
                }
            }
            else if (ext == ".bnsc" || ext == ".bncg" || ext == ".ncgr" || ext == ".bncl" || ext == ".nclr")
            {
                DqixTextureMemberPreview old = DqixTextureMember.Read(new DqixTextureMemberSource(Leaf(path), bytes), siblings);
                if (old.Ok)
                {
                    string png = Path.Combine(tempDir, "preview.png");
                    target.Status = "pass"; target.Kind = ext == ".bnsc" ? "texture-member-screen-png" : ext == ".bncg" ? "texture-member-tile-sheet-png" : ext == ".ncgr" ? "texture-member-tile-sheet-png" : "texture-member-palette-swatch-png";
                    target.Outputs = 1;
                    try
                    {
                        if (old.Bitmap != null)
                        {
                            using (old) { old.Bitmap.Save(png, ImageFormat.Png); }
                            target.OutputSha = CheckPngAndHash(target, png);
                        }
                        else { target.OutputSha = Hash(Encoding.UTF8.GetBytes(old.Describe())); }
                        target.Reason = ""; return;
                    }
                    catch { /* fall through to cov-gap route */ }
                }
                failReason = old.Reason;
                if (ext == ".bnsc")
                {
                    DqixCovGapExports.TextureResult tr; string why;
                    string png = Path.Combine(tempDir, "screen.png");
                    if (DqixCovGapExports.TryExportScreen(bytes, path, siblings, png, out tr, out why))
                    {
                        target.Status = "pass"; target.Reason = ""; target.Kind = "bnsc-screen-tile-fit-png";
                        target.Outputs = 1; target.OutputSha = CheckPngAndHash(target, png); return;
                    }
                    failReason = why;
                }
                else if (ext == ".bncg")
                {
                    DqixCovGapExports.TextureResult tr; string why;
                    string png = Path.Combine(tempDir, "tiles.png");
                    if (DqixCovGapExports.TryExportTile(bytes, path, siblings, png, out tr, out why))
                    {
                        target.Status = "pass"; target.Reason = ""; target.Kind = "bncg-tile-fit-png";
                        target.Outputs = 1; target.OutputSha = CheckPngAndHash(target, png); return;
                    }
                    failReason = why;
                }
                else if (ext == ".ncgr")
                {
                    DqixCovGapExports.NcgrCellResult nr; string why;
                    string outDir = Path.Combine(tempDir, "ncgr");
                    Directory.CreateDirectory(outDir);
                    List<DqixTextureMemberSource> ncgrSiblings = ResolveNcgrSiblings(new DqixTextureMemberSource(Leaf(path), bytes), siblings);
                    if (DqixCovGapExports.TryExportNcgr(bytes, path, ncgrSiblings, outDir, out nr, out why))
                    {
                        string[] files = Directory.GetFiles(outDir, "*.png", SearchOption.TopDirectoryOnly);
                        Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                        if (files.Length == 0) throw new InvalidDataException("NCGR preview produced no PNGs");
                        target.Status = "pass"; target.Reason = ""; target.Kind = "ncgr-obj-cell-png";
                        target.Outputs = files.Length; target.OutputSha = CheckPngAndHash(target, files[0]); return;
                    }
                    failReason = why;
                }
            }
            target.Status = "refused"; target.Kind = "texture-member-preview"; target.Reason = failReason.Length > 0 ? failReason : "texture-member preview refused";
            target.Outputs = 0; target.OutputSha = "";
        }

        static void ProcessOne(Target target, byte[] bytes, string workspace, string stage, DqixResourceSession session, Dictionary<string, List<DqixInventoryRow>> siblingsByParent, Dictionary<string, List<DqixInventoryRow>> looseByDir, Dictionary<string, List<DqixTextureMemberSource>> siblingCache, long[] siblingCacheBytes, ConcurrentQueue<string> siblingFailures, string tempRoot, CancellationToken token)
        {
            Stopwatch clock = Stopwatch.StartNew();
            string fam = target.Entry.ResourceCategory ?? "";
            string path = target.Entry.OriginalPath ?? "";
            string ext = ExtractExtension(path);
            string tempDir = Path.Combine(tempRoot, "p" + target.Index.ToString("D5") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tempDir);
            try
            {
                string hash;
                if (fam == "text")
                {
                    if (ext == ".dat")
                    {
                        DqixCovGapExports.TextResult tr = DqixCovGapExports.ExportText(bytes, path, tempDir, "table");
                        string json = Path.Combine(tempDir, "table.json");
                        if (!File.Exists(json)) throw new InvalidDataException("text preview wrote no table.json");
                        target.Status = "pass"; target.Reason = ""; target.Kind = "text-table-parsed";
                        target.Outputs = tr.Rows; target.OutputSha = HashFile(json); target.OutputFile = json;
                    }
                    else if (ext == ".mes")
                    {
                        byte[] decoded = bytes;
                        if (decoded.Length >= 4 && decoded[0] == 0x10) { try { decoded = DqixLzDecompressor.DecompressLz10(decoded); } catch { } }
                        DqixCovGapExports.MesResult mr = DqixCovGapExports.ExportMes(decoded, path, tempDir, "mes");
                        string png = Path.Combine(tempDir, "mes.png");
                        target.Status = "pass"; target.Reason = ""; target.Kind = "mes-glyph-occupancy-sheet-png";
                        target.Outputs = mr.GlyphCount; target.OutputSha = CheckPngAndHash(target, png);
                    }
                    else if (ext == ".nat")
                    {
                        DqixCovGapExports.NatResult nr = DqixCovGapExports.ExportNatString(bytes, path, tempDir, "nat");
                        string json = Path.Combine(tempDir, "nat.json");
                        target.Status = "pass"; target.Reason = ""; target.Kind = "nat-string-bank";
                        target.Outputs = nr.Count; target.OutputSha = HashFile(json); target.OutputFile = json;
                    }
                    else throw new InvalidDataException(target.ExistingReason.Length > 0 ? target.ExistingReason : "no text preview route for ." + ext.TrimStart('.'));
                }
                else if (fam == "texture-member")
                {
                    List<DqixTextureMemberSource> siblings = new List<DqixTextureMemberSource>();
                    string parent = target.Entry.ParentResourceId ?? "";
                    if (parent.Length > 0 && siblingsByParent.ContainsKey(parent))
                    {
                        lock (siblingCache)
                        {
                            if (!siblingCache.TryGetValue(parent, out siblings))
                            {
                                siblings = new List<DqixTextureMemberSource>();
                                long groupBytes = 0;
                                foreach (DqixInventoryRow sibling in siblingsByParent[parent])
                                {
                                    token.ThrowIfCancellationRequested();
                                    if (sibling == null || !IsImageOrNcer(sibling.OriginalFilename)) continue;
                                    if (sibling.Size <= 0 || sibling.Size > DqixTextureMember.MaxMemberBytes) continue;
                                    if (ReferenceEquals(sibling, target.Entry) || String.Equals(sibling.ResourceId, target.Entry.ResourceId, StringComparison.Ordinal))
                                    {
                                        // The current row is not its own dependency. Keep one copy in the shared
                                        // parent list (from the bytes already materialized) so other rows of this
                                        // parent can still pair with it; the per-row list below drops it.
                                        if (bytes.Length > 0 && bytes.Length <= DqixTextureMember.MaxMemberBytes)
                                        {
                                            siblings.Add(new DqixTextureMemberSource(Leaf(sibling.OriginalPath), bytes));
                                            groupBytes += bytes.LongLength;
                                        }
                                        continue;
                                    }
                                    try
                                    {
                                        byte[] siblingData = ReadRowBytes(session, sibling);
                                        siblings.Add(new DqixTextureMemberSource(Leaf(sibling.OriginalPath), siblingData));
                                        groupBytes += siblingData.LongLength;
                                    }
                                    catch (OperationCanceledException) { throw; }
                                    catch (Exception error)
                                    {
                                        // Keep the failed dependency out of the pairing set, but report which
                                        // sibling failed and why instead of silently swallowing the error.
                                        siblingFailures.Enqueue((target.Entry.ResourceId ?? "") + " sibling " + (sibling.ResourceId ?? "") + " (" + (sibling.OriginalPath ?? "") + "): " + error.Message);
                                    }
                                }
                                if (siblingCache.Count >= SiblingCacheLimit || siblingCacheBytes[0] + groupBytes > SiblingCacheByteLimit)
                                {
                                    siblingCache.Clear();
                                    siblingCacheBytes[0] = 0;
                                }
                                siblingCache[parent] = siblings;
                                siblingCacheBytes[0] += groupBytes;
                            }
                        }
                    }
                    // Exclude the current row from its own sibling list (same leaf-name rule as the
                    // pairing reader); the shared cache keeps the full parent list for other rows.
                    List<DqixTextureMemberSource> rowSiblings = new List<DqixTextureMemberSource>();
                    string selfName = Leaf(target.Entry.OriginalPath);
                    foreach (DqixTextureMemberSource source in siblings)
                        if (!String.Equals(source.Name, selfName, StringComparison.OrdinalIgnoreCase)) rowSiblings.Add(source);
                    string targetPathNorm = (target.Entry.OriginalPath ?? "").Replace('\\', '/');
                    string targetLeaf = Leaf(targetPathNorm);
                    int targetDot = targetLeaf.LastIndexOf('.');
                    string targetExt = targetDot < 0 ? "" : targetLeaf.Substring(targetDot).ToLowerInvariant();
                    if (parent.Length == 0 && targetExt == ".ncgr" && targetDot > 0 && looseByDir != null)
                    {
                        int slashAt = targetPathNorm.LastIndexOf('/');
                        string dir = slashAt >= 0 ? targetPathNorm.Substring(0, slashAt) : "";
                        string stem = targetLeaf.Substring(0, targetDot);
                        List<DqixInventoryRow> looseRows;
                        if (looseByDir.TryGetValue(dir, out looseRows))
                        {
                            foreach (DqixInventoryRow looseRow in looseRows)
                            {
                                string lp = (looseRow.OriginalPath ?? "").Replace('\\', '/');
                                string lf = Leaf(lp);
                                int ld = lf.LastIndexOf('.');
                                if (ld <= 0) continue;
                                string le = lf.Substring(ld).ToLowerInvariant();
                                if ((le == ".ncer" || le == ".nclr") && String.Equals(lf.Substring(0, ld), stem, StringComparison.OrdinalIgnoreCase))
                                {
                                    try { rowSiblings.Add(new DqixTextureMemberSource(lf, ReadRowBytes(session, looseRow))); }
                                    catch (OperationCanceledException) { throw; }
                                    catch (Exception error) { siblingFailures.Enqueue((target.Entry.ResourceId ?? "") + " loose sibling " + (looseRow.ResourceId ?? "") + ": " + error.Message); }
                                }
                            }
                        }
                    }
                    string png = "";
                    TryTextureMember(target, bytes, rowSiblings, tempDir, ref png);
                    if (target.Status != "pass")
                    {
                        string e = target.Reason;
                        throw new InvalidDataException(e.Length > 0 ? e : "texture-member preview refused");
                    }
                }
                else if (fam == "unknown")
                {
                    if (DqixAllFilesRoute.GameFontBank(target.Entry).Length > 0)
                    {
                        string bank = DqixAllFilesRoute.GameFontBank(target.Entry);
                        string fiPath = "data/data/pack_lv5/fi_" + bank + ".bin";
                        string fdPath = "data/data/pack_lv5/fd_" + bank + ".bin";
                        throw new InvalidDataException("font bank pair is handled in Run before ProcessOne");
                    }
                    else if (TdataSection(target.Entry) >= 0)
                    {
                        DqixCovGapExports.TdataResult tr = DqixCovGapExports.ExportTdata(bytes, path, tempDir, "section");
                        string json = Path.Combine(tempDir, "section.json");
                        target.Status = "pass"; target.Reason = ""; target.Kind = "tdata-table-parsed";
                        target.Outputs = tr.Count; target.OutputSha = HashFile(json); target.OutputFile = json;
                    }
                    else if (path.Contains("/.svn/") || path.Contains("!.svn/"))
                    {
                        target.Status = "refused"; target.Kind = ""; target.Reason = "Subversion administrative metadata path (.svn) inside an archive container; version-control working copy with .svn-base payload, not a game resource";
                    }
                    else throw new InvalidDataException(target.ExistingReason.Length > 0 ? target.ExistingReason : "no unknown-family preview surface for this row");
                }
                else if (fam == "model")
                {
                    string proofKind, proofScope, proofReason, proofSha; int proofOutputs;
                    bool visiblePass = ProbeModelGeometry(bytes, path, tempDir, out proofKind, out proofScope, out proofReason, out proofOutputs, out proofSha);
                    if (!visiblePass)
                    {
                        target.Status = "refused"; target.Reason = proofReason; target.Kind = proofKind; target.Scope = proofScope;
                        target.Outputs = 0; target.OutputSha = "";
                    }
                    else
                    {
                        target.Status = "pass"; target.Reason = ""; target.Kind = proofKind; target.Scope = proofScope;
                        target.Outputs = proofOutputs; target.OutputSha = proofSha;
                        target.OutputFile = Path.Combine(tempDir, "model.png");
                    }
                }
                else if (fam == "rom-region")
                {
                    DqixCovGapExports.BannerResult br = DqixCovGapExports.ExportBanner(bytes, path, tempDir, "banner");
                    string png = Path.Combine(tempDir, "banner.png");
                    target.Status = "pass"; target.Reason = ""; target.Kind = "nds-banner-png";
                    target.Outputs = 1; target.OutputSha = CheckPngAndHash(target, png);
                }
                else if (fam == "package")
                {
                    byte[] packageBytes = bytes;
                    bool directGpc = packageBytes.Length >= 4 && (Encoding.ASCII.GetString(packageBytes, 0, 4) == "GPC1" || Encoding.ASCII.GetString(packageBytes, 0, 4) == "GPC2");
                    if (!directGpc)
                    {
                        try { packageBytes = DqixGpcVerifier.Decode(packageBytes).Data; } catch { packageBytes = bytes; }
                    }
                    DqixPackage pkg = DqixPackage.Read(packageBytes, path);
                    if (pkg == null || pkg.MemberCount == 0) throw new InvalidDataException(target.ExistingReason.Length > 0 ? target.ExistingReason : "package member list is empty");
                    string names = String.Join("\n", pkg.Members.Select(m => m.Name ?? "").ToArray());
                    target.Status = "pass"; target.Reason = ""; target.Kind = "package-member-list";
                    target.Outputs = pkg.MemberCount; target.OutputSha = Hash(Encoding.UTF8.GetBytes(names));
                }
                else if (fam == "map")
                {
                    target.Status = "refused"; target.Kind = "map-scene-per-area-preview"; target.Reason = "map scene preview is rendered per assembled multi-row area; this row's verified converted export is the area glTF/OBJ and no per-row still preview is recorded";
                }
                else if (fam == "code")
                {
                    target.Status = "refused"; target.Kind = "code-no-visual-preview"; target.Reason = "code bytes have no visual preview surface; raw/hex and lossless C byte-array export are recorded";
                }
                else if (fam == "animation")
                {
                    target.Status = "refused"; target.Kind = "animation-frame-preview-render"; target.Reason = target.ExistingReason.Length > 0 ? target.ExistingReason : "animation clip has no renderable frame preview in this pass";
                }
                else if (fam == "movie")
                {
                    target.Status = "refused"; target.Kind = "movie-preview-not-row-measured"; target.Reason = "movie MODS playback has no recorded per-row still in this pass; MP4 export is recorded separately";
                }
                else if (fam == "audio")
                {
                    target.Status = "refused"; target.Kind = "audio-preview-not-row-measured"; target.Reason = target.ExistingReason.Length > 0 ? target.ExistingReason : "audio archive has no per-row visual preview in this pass";
                }
                else
                {
                    target.Status = "refused"; target.Kind = ""; target.Reason = target.ExistingReason.Length > 0 ? target.ExistingReason : "no product preview route for this row in this pass";
                }
            }
            catch (Exception error)
            {
                if (target.Status != "pass")
                {
                    target.Status = "refused";
                    if (String.IsNullOrEmpty(target.Reason)) target.Reason = error.Message;
                    target.Outputs = 0; target.OutputSha = "";
                }
            }
            finally
            {
                try { FinalizeTarget(target); }
                catch
                {
                    if (target.Status == "pass")
                    {
                        target.Status = "refused"; target.Reason = "preview output classification failed"; target.Kind = "";
                        target.Outputs = 0; target.OutputSha = ""; target.PixelState = "not_png"; target.PreviewState = "refused_named";
                    }
                }
                try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
                target.ElapsedMs = clock.ElapsedMilliseconds;
            }
        }

        public static string Run(string inventoryPath, string ledgerPath, string canonicalPreviewPath, string workspace, string rom, string outCsv, string tempRoot, string codeCommit, string runId, int workers, CancellationToken token = default(CancellationToken))
        {
            return RunCore(inventoryPath, ledgerPath, canonicalPreviewPath, workspace, rom, outCsv, tempRoot, codeCommit, runId, workers, "", token);
        }
        public static string Run(string inventoryPath, string ledgerPath, string canonicalPreviewPath, string workspace, string rom, string outCsv, string tempRoot, string codeCommit, string runId, int workers, string outputRoot)
        {
            return RunCore(inventoryPath, ledgerPath, canonicalPreviewPath, workspace, rom, outCsv, tempRoot, codeCommit, runId, workers, outputRoot ?? "", default(CancellationToken));
        }
        static string RunCore(string inventoryPath, string ledgerPath, string canonicalPreviewPath, string workspace, string rom, string outCsv, string tempRoot, string codeCommit, string runId, int workers, string outputRoot, CancellationToken token)
        {
            string retainRoot = String.IsNullOrWhiteSpace(outputRoot) ? "" : Path.GetFullPath(outputRoot);
            string manifestDir = Path.GetDirectoryName(Path.GetFullPath(outCsv)) ?? "";
            Dqix.Working.DqixUniversalInventory inventory = DqixUniversalInventoryJson.Load(inventoryPath);
            Dictionary<string, DqixInventoryRow> byId = inventory.Entries.ToDictionary(r => r.ResourceId, StringComparer.Ordinal);
            Dictionary<string, List<string>> mapChildren = BuildMapAreaChildren(inventory);
            Dictionary<string, string> existingReasons = new Dictionary<string, string>(StringComparer.Ordinal);
            List<string[]> previewRows = ReadCsv(canonicalPreviewPath);
            Dictionary<string, string> ph = HeaderMap(previewRows[0]);
            for (int i = 1; i < previewRows.Count; i++)
            {
                string rid = Field(previewRows[i], ph, "resource_id");
                if (rid.Length > 0) existingReasons[rid] = Field(previewRows[i], ph, "reason");
            }
            List<string[]> ledgerLines = ReadCsv(ledgerPath);
            Dictionary<string, string> lh = HeaderMap(ledgerLines[0]);
            List<Target> targets = new List<Target>();
            for (int i = 1; i < ledgerLines.Count; i++)
            {
                string[] r = ledgerLines[i];
                if (Field(r, lh, "non_gap") != "1" || Field(r, lh, "preview") != "no") continue;
                string rid = Field(r, lh, "resource_id");
                DqixInventoryRow entry;
                if (!byId.TryGetValue(rid, out entry)) throw new InvalidDataException("ledger preview=no row is not in inventory: " + rid);
                string reason;
                existingReasons.TryGetValue(rid, out reason);
                Target t = new Target(); t.Index = targets.Count + 1; t.Entry = entry; t.ExistingReason = reason ?? "";
                t.RetainRoot = retainRoot; t.RetainBaseDir = manifestDir;
                if ((entry.ResourceCategory ?? "") == "map") SetMapUnit(t, mapChildren);
                targets.Add(t);
            }
            if (targets.Count != 13605) throw new InvalidDataException("selected preview=no non-gap rows = " + targets.Count + ", expected 13605");
            Dictionary<string, List<DqixInventoryRow>> siblingsByParent = new Dictionary<string, List<DqixInventoryRow>>(StringComparer.Ordinal);
            Dictionary<string, List<DqixInventoryRow>> looseByDir = new Dictionary<string, List<DqixInventoryRow>>(StringComparer.OrdinalIgnoreCase);
            foreach (DqixInventoryRow row in inventory.Entries)
            {
                string parent = row.ParentResourceId ?? "";
                if (parent.Length == 0)
                {
                    string p = (row.OriginalPath ?? "").Replace('\\', '/');
                    int slashAt = p.LastIndexOf('/');
                    string dir = slashAt >= 0 ? p.Substring(0, slashAt) : "";
                    List<DqixInventoryRow> looseList;
                    if (!looseByDir.TryGetValue(dir, out looseList)) { looseList = new List<DqixInventoryRow>(); looseByDir[dir] = looseList; }
                    looseList.Add(row);
                    continue;
                }
                List<DqixInventoryRow> list;
                if (!siblingsByParent.TryGetValue(parent, out list)) { list = new List<DqixInventoryRow>(); siblingsByParent[parent] = list; }
                list.Add(row);
            }
            // Keep the four game-font bank rows available for pair lookup by path.
            Dictionary<string, DqixInventoryRow> byPath = new Dictionary<string, DqixInventoryRow>(StringComparer.OrdinalIgnoreCase);
            foreach (DqixInventoryRow row in inventory.Entries) if (!String.IsNullOrEmpty(row.OriginalPath)) byPath[row.OriginalPath.Replace('\\', '/')] = row;
            Directory.CreateDirectory(tempRoot);
            string stageRoot = Path.Combine(tempRoot, "stage"); Directory.CreateDirectory(stageRoot);
            Dictionary<string, List<DqixTextureMemberSource>> siblingCache = new Dictionary<string, List<DqixTextureMemberSource>>(StringComparer.Ordinal);
            long[] siblingCacheBytes = new long[1];
            ConcurrentQueue<string> siblingFailures = new ConcurrentQueue<string>();
            int workerCount = Math.Max(1, Math.Min(8, workers));
            int done = 0, pass = 0, refused = 0;
            // Non-model rows are light and share the sibling cache; models dominate the run and render in parallel.
            List<Target> models = targets.Where(t => (t.Entry.ResourceCategory ?? "") == "model").ToList();
            List<Target> others = targets.Where(t => (t.Entry.ResourceCategory ?? "") != "model").ToList();
            using (DqixResourceSession session = DqixResourceAccess.Open(rom))
            {
                foreach (Target t in others)
                {
                    string sha;
                    try
                    {
                        byte[] bytes = ReadMaterialized(session, t.Entry, workspace, stageRoot, out sha);
                        if ((t.Entry.ResourceCategory ?? "") == "unknown" && DqixAllFilesRoute.GameFontBank(t.Entry).Length > 0)
                        {
                            // Game font rows need both fi and fd bytes; use the materialized pair via path lookup.
                            string bank = DqixAllFilesRoute.GameFontBank(t.Entry);
                            DqixInventoryRow fiRow, fdRow;
                            byPath.TryGetValue("data/data/pack_lv5/fi_" + bank + ".bin", out fiRow);
                            byPath.TryGetValue("data/data/pack_lv5/fd_" + bank + ".bin", out fdRow);
                            if (fiRow == null || fdRow == null) throw new InvalidDataException("font bank pair missing from inventory for " + t.Entry.OriginalPath);
                            byte[] fiBytes = t.Entry.OriginalPath.EndsWith("fi_" + bank + ".bin", StringComparison.OrdinalIgnoreCase) ? bytes : ReadRowBytes(session, fiRow);
                            byte[] fdBytes = t.Entry.OriginalPath.EndsWith("fd_" + bank + ".bin", StringComparison.OrdinalIgnoreCase) ? bytes : ReadRowBytes(session, fdRow);
                            DqixGameFont font = DqixGameFont.Parse(fiBytes, fdBytes, bank);
                            string sheetParent = Path.Combine(tempRoot, "font-" + t.Index); Directory.CreateDirectory(sheetParent);
                            string folder = font.ExportSheet(sheetParent);
                            string sheet = Path.Combine(folder, "sheet-" + bank + ".png");
                            t.Status = "pass"; t.Reason = ""; t.Kind = "game-font-sheet-png"; t.Outputs = font.GlyphCount; t.OutputSha = CheckPngAndHash(t, sheet);
                            FinalizeTarget(t);
                            try { Directory.Delete(sheetParent, true); } catch { }
                        }
                        else
                        {
                            ProcessOne(t, bytes, workspace, stageRoot, session, siblingsByParent, looseByDir, siblingCache, siblingCacheBytes, siblingFailures, tempRoot, token);
                        }
                    }
                    catch (Exception error)
                    {
                        if (t.Status != "pass") { t.Status = "refused"; t.Reason = String.IsNullOrEmpty(t.Reason) ? error.Message : t.Reason; t.Outputs = 0; t.OutputSha = ""; }
                    }
                    done++;
                    if (t.Status == "pass") pass++; else refused++;
                    if (done % 250 == 0 || done == others.Count) Console.WriteLine("preview progress non-model " + done + "/" + others.Count + " pass=" + pass + " refused=" + refused);
                }
            }
            int modelDone = 0, modelPass = 0, modelRefused = 0;
            ThreadLocal<DqixResourceSession> threadSession = new ThreadLocal<DqixResourceSession>(() => DqixResourceAccess.Open(rom), true);
            ConcurrentBag<Target> modelResults = new ConcurrentBag<Target>();
            try
            {
                Parallel.ForEach(models, new ParallelOptions { MaxDegreeOfParallelism = workerCount, CancellationToken = token }, t =>
                {
                    DqixResourceSession session = threadSession.Value;
                    string stage = Path.Combine(stageRoot, "w" + Thread.CurrentThread.ManagedThreadId.ToString(CultureInfo.InvariantCulture));
                    Directory.CreateDirectory(stage);
                    string sha;
                    try
                    {
                        byte[] bytes = ReadMaterialized(session, t.Entry, workspace, stage, out sha);
                        ProcessOne(t, bytes, workspace, stage, session, siblingsByParent, looseByDir, siblingCache, siblingCacheBytes, siblingFailures, tempRoot, token);
                    }
                    catch (Exception error)
                    {
                        if (t.Status != "pass") { t.Status = "refused"; t.Reason = String.IsNullOrEmpty(t.Reason) ? error.Message : t.Reason; t.Outputs = 0; t.OutputSha = ""; }
                    }
                    modelResults.Add(t);
                    int d = Interlocked.Increment(ref modelDone);
                    if (t.Status == "pass") Interlocked.Increment(ref modelPass); else Interlocked.Increment(ref modelRefused);
                    if (d % 500 == 0 || d == models.Count) Console.WriteLine("preview progress model " + d + "/" + models.Count + " pass=" + modelPass + " refused=" + modelRefused);
                });
            }
            finally { foreach (DqixResourceSession s in threadSession.Values) { try { s.Dispose(); } catch { } } }
            targets = others.Concat(modelResults.OrderBy(t => t.Index)).OrderBy(t => t.Index).ToList();
            string outDir = Path.GetDirectoryName(Path.GetFullPath(outCsv)); if (!String.IsNullOrEmpty(outDir)) Directory.CreateDirectory(outDir);
            StringBuilder csv = new StringBuilder();
            csv.AppendLine("resource_id,content_sha256,status,reason,original_path,family,viewer_target,scope,preview_kind,output_count,output_sha256,inventory_sha256,code_commit,exe_sha256,run_id,elapsed_ms,output_path,pixel_state,non_background_pixels,image_width,image_height,preview_state,unit_kind,unit_id,child_resource_ids");
            int totalPass = 0, totalRefused = 0;
            int fullRowPass = 0, visibleGeometryPass = 0, partialPass = 0, invisibleRefused = 0;
            foreach (Target t in targets)
            {
                EnsurePreviewDefaults(t);
                if (t.Status == "pass") totalPass++; else totalRefused++;
                if (t.Status == "pass")
                {
                    if (t.Scope == ScopeFullRow) fullRowPass++;
                    else if (t.Scope == ScopeVisibleGeometry) visibleGeometryPass++;
                    else if (t.Scope == ScopePartial) partialPass++;
                }
                else if (t.Scope == ScopeNone) invisibleRefused++;
                if (t.Status == "pass" && t.OutputSha.Length > 0 && t.OutputSha.Length != 64) throw new InvalidDataException("pass output SHA is not 64 hex for " + t.Entry.ResourceId);
                if (t.Status != "pass" && String.IsNullOrWhiteSpace(t.Reason)) throw new InvalidDataException("refused row has no reason: " + t.Entry.ResourceId);
                csv.AppendLine(String.Join(",", new string[] {
                    Csv(t.Entry.ResourceId), Csv(t.Entry.SHA256), Csv(t.Status), Csv(t.Status == "pass" ? "" : t.Reason),
                    Csv(t.Entry.OriginalPath), Csv(t.Entry.ResourceCategory), Csv(ViewerTarget(t.Entry)), Csv(t.Scope), Csv(t.Kind),
                    Csv(t.Outputs.ToString(CultureInfo.InvariantCulture)), Csv(t.OutputSha), Csv(InventorySha), Csv(codeCommit), "", Csv(runId),
                    Csv(t.ElapsedMs.ToString(CultureInfo.InvariantCulture)),
                    Csv(t.OutputPath), Csv(t.PixelState),
                    Csv(t.NonBackgroundPixels.ToString(CultureInfo.InvariantCulture)),
                    Csv(t.ImageWidth.ToString(CultureInfo.InvariantCulture)),
                    Csv(t.ImageHeight.ToString(CultureInfo.InvariantCulture)),
                    Csv(t.PreviewState), Csv(t.UnitKind), Csv(t.UnitId), Csv(t.ChildResourceIds)
                }));
            }
            File.WriteAllText(outCsv, csv.ToString(), new UTF8Encoding(false));
            string summary = "{\"Rows\":" + targets.Count + ",\"PreviewPass\":" + totalPass + ",\"PreviewRefused\":" + totalRefused +
                ",\"ReaderFullRowPass\":" + fullRowPass + ",\"VisibleGeometryPass\":" + visibleGeometryPass + ",\"PartialPass\":" + partialPass +
                ",\"IntentionallyInvisibleRefused\":" + invisibleRefused + ",\"RunId\":\"" + runId + "\"}";
            File.WriteAllText(outCsv + ".summary.json", summary, new UTF8Encoding(false));
            Console.WriteLine(summary);
            if (!siblingFailures.IsEmpty)
            {
                string[] failures = siblingFailures.ToArray();
                Array.Sort(failures, StringComparer.Ordinal);
                File.WriteAllLines(outCsv + ".sibling-failures.log", failures, new UTF8Encoding(false));
                Console.WriteLine("sibling dependency read failures: " + failures.Length);
                for (int i = 0; i < failures.Length && i < 50; i++) Console.WriteLine("sibling dependency read failure: " + failures[i]);
            }
            return summary;
        }
    }
}
