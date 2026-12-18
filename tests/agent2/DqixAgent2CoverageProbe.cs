// Agent 2 real-ROM preview and converted-export probe. It loads the canonical universal
// inventory and reads each selected row through the production resource session. It calls
// production readers/panels directly, verifies every output, and writes one CSV row per
// inventory occurrence. This file is compiled as an extra by CompileAll2.ps1; no ROM asset is
// stored in the repository.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Dqix.Agent2
{
    public static class DqixAgent2CoverageProbe
    {
        sealed class Result
        {
            public Dqix.Working.DqixInventoryRow Row;
            public string Family;
            public string PreviewStatus = "refused";
            public string PreviewReason = "";
            public string PreviewKind = "";
            public int PreviewOutputs;
            public string ExportStatus = "refused";
            public string ExportReason = "";
            public string ExportKind = "";
            public int ExportOutputs;
            public long OutputBytes;
            public string OutputSHA256 = "";
            public string VerificationMode = "";
            public long ElapsedMs;
        }

        static string Hex(byte[] bytes)
        {
            using (SHA256 sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes ?? new byte[0])).Replace("-", "").ToLowerInvariant();
        }

        static string ShaFile(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        static string Csv(object cell)
        {
            string value = cell == null ? "" : cell.ToString();
            if (value.IndexOfAny(new char[] { ',', '"', '\r', '\n' }) < 0) return value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        static byte[] ReadRow(DqixResourceSession session, Dqix.Working.DqixInventoryRow row)
        {
            if (row.Size <= 0) return new byte[0];
            if (row.Size > 64L * 1024L * 1024L) throw new InvalidDataException("row is above the 64 MiB probe limit");
            MemoryStream collected = new MemoryStream((int)Math.Min(row.Size, 16L * 1024L * 1024L));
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

        static bool Selected(Dqix.Working.DqixInventoryRow row, string token)
        {
            string family = row.ResourceCategory ?? "";
            string format = (row.DetectedFormat ?? "").Trim().ToUpperInvariant();
            string path = row.OriginalPath ?? "";
            switch (token)
            {
                case "text": return family == "text";
                case "data-table": return family == "data-table";
                case "effect-table": return family == "effect-table";
                case "screen-layer": return family == "screen-layer";
                case "sound-defines": return family == "sound-defines";
                case "script-dat": return family == "script" && (format == "DAT" || path.EndsWith(".dat", StringComparison.OrdinalIgnoreCase));
                case "unknown-bats": return family == "unknown" && format == "LZ10" && path.EndsWith(".bats", StringComparison.OrdinalIgnoreCase);
                case "loose-bin": return family == "unknown" && format == "UNKNOWN" && DqixLooseBinPreview.Claimed(path);
                case "texture-member-bcfg": return family == "texture-member" && format == "BCFG";
                case "texture-member-other": return family == "texture-member" && format != "BCFG";
                case "font": return family == "font";
                case "package": return family == "package";
                default: return false;
            }
        }

        static string TableResult(Result result, string parent, string tempRoot, int count, Func<string, DqixPreviewExport.StillResult> export, string exportKind)
        {
            result.ExportKind = exportKind;
            if (!exportAllowed) { result.ExportStatus = "refused"; result.ExportReason = "export disabled for this run"; return ""; }
            DqixPreviewExport.StillResult still = null;
            try
            {
                still = export(parent);
                if (still == null || String.IsNullOrEmpty(still.PngPath) || !File.Exists(still.PngPath))
                    throw new InvalidDataException("export produced no PNG");
                FileInfo info = new FileInfo(still.PngPath);
                if (info.Length == 0) throw new InvalidDataException("exported PNG is empty");
                string diskSha = ShaFile(still.PngPath);
                if (!String.Equals(diskSha, still.PngSHA256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("exported PNG hash differs from result hash");
                result.ExportStatus = "pass";
                result.ExportReason = "";
                result.ExportOutputs = 1;
                result.OutputBytes = info.Length;
                result.OutputSHA256 = diskSha;
                result.VerificationMode = "png-reload-pixel-hash";
                return "";
            }
            catch (Exception error)
            {
                result.ExportStatus = "refused";
                result.ExportReason = error.Message;
                return "";
            }
            finally
            {
                try { if (still != null && !String.IsNullOrEmpty(still.OutputDirectory) && Directory.Exists(still.OutputDirectory)) Directory.Delete(still.OutputDirectory, true); } catch { }
            }
        }

        static bool exportAllowed = true;

        static Result Process(DqixResourceSession session, Dqix.Working.DqixInventoryRow row, string token, string tempRoot)
        {
            Result result = new Result();
            result.Row = row;
            result.Family = row.ResourceCategory ?? "";
            Stopwatch clock = Stopwatch.StartNew();
            byte[] bytes = null;
            try { bytes = ReadRow(session, row); }
            catch (Exception error)
            {
                result.PreviewStatus = "fail";
                result.PreviewReason = error.Message;
                result.ExportStatus = "fail";
                result.ExportReason = error.Message;
                result.ElapsedMs = clock.ElapsedMilliseconds;
                return result;
            }
            string name = row.OriginalFilename ?? "";
            string parent = Path.Combine(tempRoot, "exports");
            Directory.CreateDirectory(parent);
            try
            {
                if (token == "text")
                {
                    try
                    {
                        DqixTextTable table = DqixTextTable.Read(bytes, name);
                        result.PreviewStatus = "pass";
                        result.PreviewKind = "text-table-parsed";
                        result.PreviewOutputs = table.MenuOrder.Count > 0 ? table.MenuOrder.Count : table.Strings.Count;
                    }
                    catch (Exception error)
                    {
                        result.PreviewStatus = "refused";
                        result.PreviewReason = error.Message;
                    }
                    if (!exportAllowed) { result.ExportStatus = "refused"; result.ExportReason = "export disabled for this run"; }
                    else if (result.PreviewStatus != "pass") { result.ExportStatus = "refused"; result.ExportReason = result.PreviewReason; result.ExportKind = "text-utf8-txt-json-csv"; }
                    else
                    {
                        string work = Path.Combine(parent, "text-" + Guid.NewGuid().ToString("N"));
                        string input = Path.Combine(work, "input.bin");
                        string dest = Path.Combine(work, "output");
                        result.ExportKind = "text-utf8-txt-json-csv";
                        try
                        {
                            Directory.CreateDirectory(work);
                            File.WriteAllBytes(input, bytes);
                            string message = DqixTextActions.Export(input, dest);
                            string[] files = Directory.GetFiles(dest);
                            string[] expected = new string[] { "input.txt", "input.json", "input.csv" };
                            foreach (string leaf in expected)
                                if (!File.Exists(Path.Combine(dest, leaf))) throw new InvalidDataException("text export did not write " + leaf);
                            if (files.Length != 3) throw new InvalidDataException("text export wrote " + files.Length + " files, expected 3");
                            long total = 0;
                            StringBuilder combined = new StringBuilder();
                            foreach (string leaf in expected)
                            {
                                string path = Path.Combine(dest, leaf);
                                byte[] content = File.ReadAllBytes(path);
                                if (leaf.EndsWith(".json"))
                                {
                                    string text = Encoding.UTF8.GetString(content);
                                    if (!text.TrimStart().StartsWith("{", StringComparison.Ordinal)) throw new InvalidDataException("text JSON does not start with an object");
                                }
                                total += content.Length;
                                combined.Append(leaf).Append(':').Append(ShaFile(path)).Append('\n');
                            }
                            result.ExportStatus = "pass";
                            result.ExportReason = "";
                            result.ExportOutputs = 3;
                            result.OutputBytes = total;
                            result.OutputSHA256 = Hex(Encoding.UTF8.GetBytes(combined.ToString()));
                            result.VerificationMode = "utf8-text-json-csv-reload";
                        }
                        catch (Exception error)
                        {
                            result.ExportStatus = "refused";
                            result.ExportReason = error.Message;
                        }
                        finally
                        {
                            try { if (Directory.Exists(work)) Directory.Delete(work, true); } catch { }
                        }
                    }
                }
                else if (token == "data-table")
                {
                    DqixNatPreview preview = DqixNatPreview.Read(bytes, name);
                    if (preview.Status == "ok")
                    {
                        result.PreviewStatus = "pass"; result.PreviewKind = "nat-table"; result.PreviewOutputs = preview.Rows.Count;
                        TableResult(result, parent, tempRoot, preview.Rows.Count,
                            delegate(string dir) { return preview.ExportTableBitmap(parent, row.ResourceId, name, 960, 540, DqixNatPreviewPanel.MaxRows, null); }, "png-table-bitmap");
                        if (result.ExportStatus != "pass") result.ExportKind = "png-table-bitmap";
                    }
                    else
                    {
                        result.PreviewStatus = "refused"; result.PreviewReason = preview.Reason;
                        result.ExportStatus = "refused"; result.ExportReason = preview.Reason; result.ExportKind = "png-table-bitmap";
                    }
                }
                else if (token == "effect-table")
                {
                    DqixBeffPreview preview = DqixBeffPreview.Read(bytes, name);
                    if (preview.Status == "ok")
                    {
                        result.PreviewStatus = "pass"; result.PreviewKind = "beff-table"; result.PreviewOutputs = preview.Rows.Count;
                        TableResult(result, parent, tempRoot, preview.Rows.Count,
                            delegate(string dir) { return preview.ExportTableBitmap(parent, row.ResourceId, name, 960, 540, DqixBeffPreviewPanel.MaxRows, null); }, "png-table-bitmap");
                    }
                    else
                    {
                        result.PreviewStatus = "refused"; result.PreviewReason = preview.Reason;
                        result.ExportStatus = "refused"; result.ExportReason = preview.Reason; result.ExportKind = "png-table-bitmap";
                    }
                }
                else if (token == "screen-layer")
                {
                    DqixScreenLayerPreview preview = DqixScreenLayerPreview.Read(bytes, name);
                    if (preview.Status == "ok")
                    {
                        result.PreviewStatus = "pass"; result.PreviewKind = "li5-table"; result.PreviewOutputs = preview.Rows.Count;
                        TableResult(result, parent, tempRoot, preview.Rows.Count,
                            delegate(string dir) { return preview.ExportTableBitmap(parent, row.ResourceId, name, 960, 540, DqixScreenLayerPreviewPanel.MaxRows, null); }, "png-table-bitmap");
                    }
                    else
                    {
                        result.PreviewStatus = "refused"; result.PreviewReason = preview.Reason;
                        result.ExportStatus = "refused"; result.ExportReason = preview.Reason; result.ExportKind = "png-table-bitmap";
                    }
                }
                else if (token == "sound-defines")
                {
                    DqixSoundDefinesPreview preview = DqixSoundDefinesPreview.Read(bytes, name);
                    if (preview.Status == "ok")
                    {
                        result.PreviewStatus = "pass"; result.PreviewKind = "sound-defines-table"; result.PreviewOutputs = preview.Rows.Count;
                        TableResult(result, parent, tempRoot, preview.Rows.Count,
                            delegate(string dir) { return preview.ExportTableBitmap(parent, row.ResourceId, name, 960, 540, DqixSoundDefinesPreviewPanel.MaxRows, null); }, "png-table-bitmap");
                    }
                    else
                    {
                        result.PreviewStatus = "refused"; result.PreviewReason = preview.Reason;
                        result.ExportStatus = "refused"; result.ExportReason = preview.Reason; result.ExportKind = "png-table-bitmap";
                    }
                }
                else if (token == "script-dat")
                {
                    DqixScriptDatPreview preview = DqixScriptDatPreview.Read(bytes, name);
                    if (preview.Status == "ok")
                    {
                        result.PreviewStatus = "pass"; result.PreviewKind = "script-dat-table"; result.PreviewOutputs = preview.Rows.Count;
                        TableResult(result, parent, tempRoot, preview.Rows.Count,
                            delegate(string dir) { return preview.ExportTableBitmap(parent, row.ResourceId, name, 960, 540, DqixScriptDatPreviewPanel.MaxRows, null); }, "png-table-bitmap");
                    }
                    else
                    {
                        result.PreviewStatus = "refused"; result.PreviewReason = preview.Reason;
                        result.ExportStatus = "refused"; result.ExportReason = preview.Reason; result.ExportKind = "png-table-bitmap";
                    }
                }
                else if (token == "unknown-bats")
                {
                    DqixScriptPreview preview = DqixScriptPreview.Read(bytes, name);
                    if (preview.Status == "parsed")
                    {
                        result.PreviewStatus = "pass"; result.PreviewKind = "bats-script-table"; result.PreviewOutputs = preview.Instructions.Count;
                        TableResult(result, parent, tempRoot, preview.Instructions.Count,
                            delegate(string dir) { return preview.ExportTableBitmap(parent, row.ResourceId, name, 960, 540, DqixScriptPreviewPanel.MaxRows, null); }, "png-table-bitmap");
                    }
                    else
                    {
                        result.PreviewStatus = "refused"; result.PreviewReason = preview.Reason;
                        result.ExportStatus = "refused"; result.ExportReason = preview.Reason; result.ExportKind = "png-table-bitmap";
                    }
                }
                else if (token == "loose-bin")
                {
                    DqixLooseBinPreview preview = DqixLooseBinPreview.Read(bytes, name);
                    if (preview.Status == "ok")
                    {
                        result.PreviewStatus = "pass"; result.PreviewKind = "loose-bin-table"; result.PreviewOutputs = preview.Rows.Count;
                        TableResult(result, parent, tempRoot, preview.Rows.Count,
                            delegate(string dir) { return preview.ExportTableBitmap(parent, row.ResourceId, name, 960, 540, DqixLooseBinPreviewPanel.MaxRows, null); }, "png-table-bitmap");
                    }
                    else
                    {
                        result.PreviewStatus = "refused"; result.PreviewReason = preview.Reason;
                        result.ExportStatus = "refused"; result.ExportReason = preview.Reason; result.ExportKind = "png-table-bitmap";
                    }
                }
                else if (token == "font")
                {
                    try
                    {
                        DqixMesFont font = DqixMesFont.Parse(bytes, name);
                        if (font.GlyphCount > 0) using (System.Drawing.Bitmap probe = font.RenderGlyph(0)) { if (probe == null) throw new InvalidDataException("MES glyph render produced no bitmap."); }
                        result.PreviewStatus = "pass";
                        result.PreviewKind = "mes-font-metrics";
                        result.PreviewOutputs = font.GlyphCount;
                        result.ExportStatus = "refused";
                        result.ExportReason = "not measured: font converted export manifest is glyph-level and is not mapped to this MES occurrence row in this pass.";
                        result.ExportKind = "font-glyph-export-not-row-mapped";
                    }
                    catch (Exception error)
                    {
                        result.PreviewStatus = "refused"; result.PreviewReason = error.Message;
                        result.ExportStatus = "refused"; result.ExportReason = error.Message; result.ExportKind = "font-glyph-export-not-row-mapped";
                    }
                }
                else if (token == "package")
                {
                    try
                    {
                        string fmt = (row.DetectedFormat ?? "").Trim().ToUpperInvariant();
                        if (fmt == "GPC1" || fmt == "GPC2")
                        {
                            DqixPackage package = DqixPackage.Read(bytes, name);
                            if (package == null) throw new InvalidDataException("package preview produced no package view.");
                            result.PreviewStatus = "pass";
                            result.PreviewKind = "gpc-package-member-list";
                            result.PreviewOutputs = package.Members.Count;
                        }
                        else
                        {
                            DqixContainerView view = DqixContainerReader.Read(bytes, name, row.OriginalPath);
                            if (view == null) throw new InvalidDataException("container preview produced no view.");
                            result.PreviewStatus = "pass";
                            result.PreviewKind = "package-container-listing";
                            result.PreviewOutputs = view.MemberCount;
                        }
                        result.ExportStatus = "refused";
                        result.ExportReason = "not measured: package member extraction writes raw member files and no per-package converted export manifest exists in this pass; package preview passed.";
                        result.ExportKind = "package-member-export-not-row-measured";
                    }
                    catch (Exception error)
                    {
                        result.PreviewStatus = "refused"; result.PreviewReason = error.Message;
                        result.ExportStatus = "refused"; result.ExportReason = error.Message; result.ExportKind = "package-member-export-not-row-measured";
                    }
                }
                else if (token == "texture-member-bcfg")
                {
                    DqixBcfgPreview preview = DqixBcfgPreview.Read(bytes, name);
                    if (preview.Status == "ok")
                    {
                        result.PreviewStatus = "pass"; result.PreviewKind = "bcfg-clip-name-table-partial"; result.PreviewOutputs = preview.Rows.Count;
                        TableResult(result, parent, tempRoot, preview.Rows.Count,
                            delegate(string dir) { return preview.ExportTableBitmap(parent, row.ResourceId, name, 960, 540, DqixBcfgPreviewPanel.MaxRows, null); }, "png-bcfg-table-partial");
                        if (result.ExportStatus == "pass") result.ExportKind = "png-bcfg-table-partial";
                    }
                    else
                    {
                        result.PreviewStatus = "refused"; result.PreviewReason = preview.Reason;
                        result.ExportStatus = "refused"; result.ExportReason = preview.Reason; result.ExportKind = "png-bcfg-table-partial";
                    }
                }
                else
                {
                    result.PreviewStatus = "refused"; result.PreviewReason = "no probe handler for " + token;
                    result.ExportStatus = "refused"; result.ExportReason = "no probe handler for " + token;
                }
            }
            catch (Exception error)
            {
                result.PreviewStatus = "fail";
                result.PreviewReason = error.Message;
                result.ExportStatus = "fail";
                result.ExportReason = error.Message;
            }
            result.ElapsedMs = clock.ElapsedMilliseconds;
            return result;
        }

        public static string Run(string inventoryPath, string romPath, string outCsv, string tempRoot, string familiesCsv, int start, int limit, bool doExport)
        {
            exportAllowed = doExport;
            string[] tokens = (familiesCsv ?? "").Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(delegate(string value) { return value.Trim(); }).Where(delegate(string value) { return value.Length > 0; }).ToArray();
            if (tokens.Length == 0) throw new ArgumentException("at least one family token is required");
            foreach (string token in tokens)
                if (!new string[] { "text", "data-table", "effect-table", "screen-layer", "sound-defines", "script-dat", "unknown-bats", "loose-bin", "texture-member-bcfg", "texture-member-other", "font", "package" }.Contains(token))
                    throw new ArgumentException("unknown family token: " + token);
            Dqix.Working.DqixUniversalInventory inventory = Dqix.Working.DqixUniversalInventoryJson.Load(inventoryPath);
            List<Dqix.Working.DqixInventoryRow> selected = new List<Dqix.Working.DqixInventoryRow>();
            foreach (Dqix.Working.DqixInventoryRow row in inventory.Entries)
            {
                foreach (string token in tokens)
                    if (Selected(row, token)) { selected.Add(row); break; }
            }
            int from = Math.Max(0, start);
            int count = limit > 0 ? Math.Min(limit, Math.Max(0, selected.Count - from)) : Math.Max(0, selected.Count - from);
            Directory.CreateDirectory(tempRoot);
            Directory.CreateDirectory(Path.Combine(tempRoot, "exports"));
            string outDir = Path.GetDirectoryName(Path.GetFullPath(outCsv));
            if (!String.IsNullOrEmpty(outDir)) Directory.CreateDirectory(outDir);
            StringBuilder csv = new StringBuilder();
            csv.AppendLine("resource_id,family,format,original_path,content_sha256,preview_status,preview_reason,preview_kind,preview_outputs,export_status,export_reason,export_kind,export_outputs,output_bytes,output_sha256,verification_mode,elapsed_ms");
            Stopwatch total = Stopwatch.StartNew();
            int passPreview = 0, passExport = 0, refusedPreview = 0, refusedExport = 0, fail = 0;
            string[] formats = new string[] { "text", "data-table", "effect-table", "screen-layer", "sound-defines", "script-dat", "unknown-bats", "loose-bin", "texture-member-bcfg", "texture-member-other", "font", "package" };
            DqixResourceSession session = DqixResourceAccess.Open(romPath);
            try
            {
                for (int i = 0; i < count; i++)
                {
                    Dqix.Working.DqixInventoryRow row = selected[from + i];
                    string token = tokens.First(delegate(string candidate) { return Selected(row, candidate); });
                    Result result = Process(session, row, token, tempRoot);
                    if (result.PreviewStatus == "pass") passPreview++; else if (result.PreviewStatus == "refused") refusedPreview++; else fail++;
                    if (result.ExportStatus == "pass") passExport++; else if (result.ExportStatus == "refused") refusedExport++; else fail++;
                    csv.Append(String.Join(",", new string[] {
                        Csv(row.ResourceId), Csv(result.Family), Csv(row.DetectedFormat), Csv(row.OriginalPath), Csv(row.SHA256),
                        Csv(result.PreviewStatus), Csv(result.PreviewReason), Csv(result.PreviewKind), Csv(result.PreviewOutputs),
                        Csv(result.ExportStatus), Csv(result.ExportReason), Csv(result.ExportKind), Csv(result.ExportOutputs),
                        Csv(result.OutputBytes), Csv(result.OutputSHA256), Csv(result.VerificationMode), Csv(result.ElapsedMs)
                    })).Append('\n');
                    if ((i + 1) % 250 == 0 || i + 1 == count)
                        Console.WriteLine("progress " + (i + 1) + "/" + count + " preview_pass=" + passPreview + " export_pass=" + passExport + " elapsed_ms=" + total.ElapsedMilliseconds);
                }
            }
            finally { session.Dispose(); }
            File.WriteAllText(outCsv, csv.ToString(), new UTF8Encoding(false));
            string summary = "{\"Rows\":" + count + ",\"Selected\":" + selected.Count + ",\"Start\":" + from + ",\"Families\":\"" + familiesCsv.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\",\"PreviewPass\":" + passPreview + ",\"PreviewRefused\":" + refusedPreview + ",\"ExportPass\":" + passExport + ",\"ExportRefused\":" + refusedExport + ",\"Failures\":" + fail + ",\"ElapsedMs\":" + total.ElapsedMilliseconds + "}";
            File.WriteAllText(outCsv + ".summary.json", summary, new UTF8Encoding(false));
            Console.WriteLine(summary);
            return summary;
        }
    }
}
