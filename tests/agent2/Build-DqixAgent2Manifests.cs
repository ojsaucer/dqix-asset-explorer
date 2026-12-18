// Builds the two Agent 2 manifests (preview and converted export) with one row per canonical
// inventory occurrence. New real-ROM rows come from the Agent 2 coverage probe CSV files; rows
// already covered by the committed verified export manifests keep those exact hashes and reasons.
// Rows with no per-row evidence get a named refusal and are never counted as passes.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Dqix.Agent2
{
    public static class DqixAgent2ManifestBuilder
    {
        sealed class PreviewInfo
        {
            public string Status = "refused", Reason = "", Kind = "", OutputSHA = "", RunID = "";
            public int Outputs;
            public long Ms;
            public string Source;
        }
        sealed class ExportInfo
        {
            public string Status = "refused", Reason = "", Kind = "", OutputSHA = "", Verification = "", RunID = "existing-2026-12-16";
            public int Outputs;
            public long Bytes, Ms;
            public string Source;
        }
        static List<string[]> ReadDelimited(string path)
        {
            string text = File.ReadAllText(path, Encoding.UTF8);
            if (text.Length > 0 && text[0] == '\uFEFF') text = text.Substring(1);
            int firstLine = text.IndexOf('\n');
            string headLine = firstLine < 0 ? text : text.Substring(0, firstLine);
            char delimiter = headLine.IndexOf('\t') >= 0 ? '\t' : ',';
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
                else if (c == delimiter) { fields.Add(cell.ToString()); cell.Length = 0; }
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

        static List<Dictionary<string, string>> ReadTables(string path)
        {
            List<string[]> rows = ReadDelimited(path);
            List<Dictionary<string, string>> result = new List<Dictionary<string, string>>();
            if (rows.Count == 0) return result;
            string[] header = rows[0];
            for (int i = 0; i < header.Length; i++) header[i] = header[i].Trim().ToLowerInvariant();
            for (int r = 1; r < rows.Count; r++)
            {
                Dictionary<string, string> row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                for (int c = 0; c < header.Length; c++) row[header[c]] = c < rows[r].Length ? rows[r][c] : "";
                result.Add(row);
            }
            return result;
        }

        static string F(Dictionary<string, string> row, string key)
        {
            string value;
            return row.TryGetValue(key, out value) ? value : "";
        }

        static long L(Dictionary<string, string> row, string key)
        {
            long value;
            return long.TryParse(F(row, key), NumberStyles.Integer, CultureInfo.InvariantCulture, out value) ? value : 0;
        }

        static int I(Dictionary<string, string> row, string key)
        {
            int value;
            return int.TryParse(F(row, key), NumberStyles.Integer, CultureInfo.InvariantCulture, out value) ? value : 0;
        }

        static string Csv(object value)
        {
            string text = value == null ? "" : Convert.ToString(value, CultureInfo.InvariantCulture);
            if (text.IndexOfAny(new char[] { ',', '"', '\r', '\n' }) < 0) return text;
            return "\"" + text.Replace("\"", "\"\"") + "\"";
        }

        static void SetPreview(Dictionary<string, PreviewInfo> map, string rid, PreviewInfo info, bool overwrite)
        {
            if (!overwrite && map.ContainsKey(rid)) return;
            map[rid] = info;
        }

        static void SetExport(Dictionary<string, ExportInfo> map, string rid, ExportInfo info, bool overwrite)
        {
            if (!overwrite && map.ContainsKey(rid)) return;
            map[rid] = info;
        }

        static string ViewerTarget(Dqix.Working.DqixInventoryRow row)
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
            if (fam == "script") return fmt == "DAT" ? "Script DAT" : "Scripts";
            if (fam == "sprite") return "Sprites";
            if (fam == "battle-action") return "Battle actions";
            if (fam == "event-script") return "Event scripts";
            if (fam == "cell" || fam == "cell-animation") return "Cell";
            if (fam == "collision") return "Collision";
            if (fam == "minimap") return "Minimap";
            if (fam == "data-table") return "Data tables";
            if (fam == "effect-table") return "Effect tables";
            if (fam == "screen-layer") return "Screen layers";
            if (fam == "sound-defines") return "Sound defines";
            if (fam == "font") return "Fonts";
            if (fam == "movie") return "Movies";
            if (fam == "audio") return "Audio";
            if (fam == "unknown" && fmt == "LZ10") return "Scripts";
            if (fam == "unknown" && DqixLooseBinPreview.Claimed(row.OriginalPath)) return "Loose BIN";
            if (fam == "unknown" && Dqix.Working.DqixAllFilesRoute.GameFontBank(row).Length > 0) return "Game fonts";
            if (fam == "code" || fam == "minimap-manifest" || fam == "rom-region" || fam == "unknown") return "Generic inspector";
            return "none";
        }

        static string TextureMemberReason(Dqix.Working.DqixInventoryRow row)
        {
            string fmt = (row.DetectedFormat ?? "unknown").Trim().ToUpperInvariant();
            return fmt + " is a container member with no standalone canonical image in TEXTURE_LIBRARY; no product per-row preview or converted export exists, and the generic inspector fallback opens metadata, bounded hex and raw export.";
        }

        static string DefaultNoEvidenceReason(Dqix.Working.DqixInventoryRow row)
        {
            string fam = row.ResourceCategory ?? "";
            string fmt = (row.DetectedFormat ?? "").Trim().ToUpperInvariant();
            if (fam == "texture-member") return TextureMemberReason(row);
            if (fam == "package")
                return "not measured: package member extraction writes raw member files and no per-package converted export manifest exists in this pass; package preview container listing is recorded separately.";
            if (fam == "map")
                return "not measured: map preview/export has no per-row harness manifest in this pass.";
            if (fam == "font")
                return "not measured: font converted export manifest is glyph-level and is not mapped to this MES occurrence row in this pass.";
            if (fam == "movie")
                return "not measured: movie in-app preview has no per-row harness output in this pass; MP4 export is recorded separately.";
            if (fam == "audio")
                return "not measured: audio playback was not measured per row in this pass; one complete sequence per archive is recorded as WAV export.";
            if (fam == "model")
                return "not measured: model first-frame preview is not claimed by the glTF export; no GUI/exe build was run.";
            if (fam == "minimap-manifest") return "No viewer for minimap-manifest entries yet.";
            if (fam == "code") return "No viewer for code entries yet.";
            if (fam == "rom-region") return "No viewer for rom-region entries yet.";
            if (fam == "unreferenced") return "Unknown entry: no viewer can be chosen for it.";
            if (fam == "unknown")
            {
                if (fmt == "LZ10") return "not measured: unknown LZ10 row has no converted output in this pass.";
                string path = (row.OriginalPath ?? "").ToLowerInvariant();
                if (Dqix.Working.DqixAllFilesRoute.GameFontBank(row).Length > 0)
                    return "not measured: Game font bank preview/export has no per-row manifest in this pass.";
                if (path.Contains("data/data/tmap/tdata.gp2!tdata_") && path.Contains(".pac!") && row.OriginalFilename != null && row.OriginalFilename.EndsWith(".bin", StringComparison.OrdinalIgnoreCase))
                    return "No viewer for treasure-map tdata CountOffset section (.bin member of tdata_*.pac) yet; the 17 sections are mixed tables, not one confirmed viewer format.";
                return "Unknown entry: no specialized viewer can be chosen for it; generic inspector shows metadata, bounded hex and raw export.";
            }
            return "not measured: no per-row " + fam + " converted export evidence in this pass.";
        }

        static string CheckManifest(string path, Dictionary<string, Dqix.Working.DqixInventoryRow> byId, string inventorySha, bool export)
        {
            if (!File.Exists(path)) throw new InvalidDataException("missing manifest: " + path);
            List<Dictionary<string, string>> rows = ReadTables(path);
            if (rows.Count != 104031) throw new InvalidDataException(path + " rows = " + rows.Count + ", expected 104031");
            string[] required = export
                ? new string[] { "resource_id", "source_sha256", "status", "reason", "original_path", "family", "export_kind", "output_count", "output_bytes", "output_sha256", "verification_mode", "inventory_sha256", "code_commit", "exe_sha256", "run_id", "elapsed_ms" }
                : new string[] { "resource_id", "content_sha256", "status", "reason", "original_path", "family", "viewer_target", "scope", "preview_kind", "output_count", "output_sha256", "inventory_sha256", "code_commit", "exe_sha256", "run_id", "elapsed_ms" };
            foreach (string col in required)
                if (!rows[0].ContainsKey(col)) throw new InvalidDataException(path + " missing column " + col);
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            int pass = 0, refused = 0, fail = 0;
            foreach (Dictionary<string, string> row in rows)
            {
                string rid = F(row, "resource_id");
                Dqix.Working.DqixInventoryRow entry;
                if (!byId.TryGetValue(rid, out entry)) throw new InvalidDataException(path + " resource_id not in inventory: " + rid);
                if (!seen.Add(rid)) throw new InvalidDataException(path + " duplicate resource_id: " + rid);
                string sha = export ? F(row, "source_sha256") : F(row, "content_sha256");
                if (!String.Equals(sha, entry.SHA256, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException(path + " SHA-256 mismatch for " + rid);
                if (F(row, "original_path") != entry.OriginalPath) throw new InvalidDataException(path + " original_path mismatch for " + rid);
                if (F(row, "family") != entry.ResourceCategory) throw new InvalidDataException(path + " family mismatch for " + rid);
                if (F(row, "inventory_sha256") != inventorySha) throw new InvalidDataException(path + " inventory_sha256 mismatch for " + rid);
                if (F(row, "code_commit").Length < 7) throw new InvalidDataException(path + " code_commit empty for " + rid);
                if (F(row, "run_id").Length == 0) throw new InvalidDataException(path + " run_id empty for " + rid);
                string status = F(row, "status").Trim().ToLowerInvariant();
                if (status == "pass")
                {
                    pass++;
                    if (export && F(row, "output_sha256").Length != 64) throw new InvalidDataException(path + " pass row has no output_sha256: " + rid);
                    if (export && F(row, "verification_mode").Length == 0) throw new InvalidDataException(path + " pass row has no verification_mode: " + rid);
                }
                else if (status == "refused" || status == "fail")
                {
                    if (status == "refused") refused++; else fail++;
                    if (F(row, "reason").Trim().Length == 0) throw new InvalidDataException(path + " " + status + " row has no reason: " + rid);
                }
                else throw new InvalidDataException(path + " unknown status " + status + " for " + rid);
            }
            if (seen.Count != 104031) throw new InvalidDataException(path + " unique resource_id count = " + seen.Count + ", expected 104031");
            return "PASS " + Path.GetFileName(path) + " rows=104031 pass=" + pass + " refused=" + refused + " fail=" + fail;
        }

        public static string Validate(string inventoryPath, string manifestDir, string inventorySha)
        {
            Dqix.Working.DqixUniversalInventory inventory = Dqix.Working.DqixUniversalInventoryJson.Load(inventoryPath);
            if (inventory.Entries.Count != 104031) throw new InvalidDataException("inventory rows = " + inventory.Entries.Count + ", expected 104031");
            Dictionary<string, Dqix.Working.DqixInventoryRow> byId = new Dictionary<string, Dqix.Working.DqixInventoryRow>(StringComparer.Ordinal);
            foreach (Dqix.Working.DqixInventoryRow row in inventory.Entries) byId[row.ResourceId] = row;
            string a = CheckManifest(Path.Combine(manifestDir, "agent2-preview-manifest.csv"), byId, inventorySha, false);
            string b = CheckManifest(Path.Combine(manifestDir, "agent2-converted-export-manifest.csv"), byId, inventorySha, true);
            Console.WriteLine(a);
            Console.WriteLine(b);
            return a + " | " + b;
        }

        public static string Build(string inventoryPath, string probeDir, string workspaceFilesCsv, string repoRoot, string outPreview, string outExport, string codeCommit, string runId)
        {
            Dqix.Working.DqixUniversalInventory inventory = Dqix.Working.DqixUniversalInventoryJson.Load(inventoryPath);
            List<Dqix.Working.DqixInventoryRow> entries = inventory.Entries;
            if (entries.Count != 104031) throw new InvalidDataException("inventory row count is " + entries.Count + ", expected 104031");
            string inventorySha = "8710c8d0ee172043070d80c004b3b2e258585bb5d1572e9b41c48a00b1a360ee";
            Dictionary<string, Dqix.Working.DqixInventoryRow> byId = new Dictionary<string, Dqix.Working.DqixInventoryRow>(StringComparer.Ordinal);
            Dictionary<string, string> byPath = new Dictionary<string, string>(StringComparer.Ordinal);
            Dictionary<string, List<string>> byFamilyName = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (Dqix.Working.DqixInventoryRow row in entries)
            {
                if (row.ResourceId == null || row.SHA256 == null) throw new InvalidDataException("inventory row missing ResourceId or SHA256");
                if (byId.ContainsKey(row.ResourceId)) throw new InvalidDataException("duplicate ResourceId " + row.ResourceId);
                byId[row.ResourceId] = row;
                if (byPath.ContainsKey(row.OriginalPath)) throw new InvalidDataException("duplicate OriginalPath " + row.OriginalPath);
                byPath[row.OriginalPath] = row.ResourceId;
                string key = row.ResourceCategory + "|" + row.OriginalFilename;
                if (!byFamilyName.ContainsKey(key)) byFamilyName[key] = new List<string>();
                byFamilyName[key].Add(row.ResourceId);
            }
            Dictionary<string, PreviewInfo> preview = new Dictionary<string, PreviewInfo>(StringComparer.Ordinal);
            Dictionary<string, ExportInfo> export = new Dictionary<string, ExportInfo>(StringComparer.Ordinal);

            // Existing committed per-row converted export manifests and their preview evidence.
            string workbench = Path.Combine(repoRoot, "docs", "workbench");
            List<Dictionary<string, string>> fullRows = ReadTables(Path.Combine(workbench, "export-full-row-manifest-2026-12-16.tsv"));
            foreach (Dictionary<string, string> r in fullRows)
            {
                string fam = F(r, "family");
                if (fam == "cell" || fam == "animation" || fam == "movie" || fam == "audio") continue;
                string rid;
                if (fam == "sprite") rid = F(r, "identity");
                else
                {
                    string path = F(r, "identity");
                    if (fam == "minimap")
                    {
                        path = path.Replace('\\', '/');
                        if (path.StartsWith("data/", StringComparison.Ordinal)) path = "data/data/" + path.Substring(5);
                        path = path.Replace(" > ", "!");
                    }
                    if (!byPath.TryGetValue(path, out rid)) throw new InvalidDataException("full-row identity is not in inventory: " + fam + " " + path);
                }
                if (!byId.ContainsKey(rid)) throw new InvalidDataException("full-row row id is not inventory: " + rid);
                string status = F(r, "status").Trim().ToLowerInvariant();
                string reason = F(r, "reason");
                int outputs = I(r, "output_count"); if (outputs == 0) outputs = 1;
                long bytes = L(r, "bytes"); long ms = L(r, "ms");
                string sha = F(r, "sha256");
                string kind = fam == "minimap" ? "minimap-png" : fam == "script" ? "script-png-table" : fam == "sprite" ? "sprite-png-frames"
                    : fam == "battle-action" ? "battle-action-png-table" : fam == "event-script" ? "event-script-png-table" : "collision-png";
                ExportInfo ei = new ExportInfo { Status = status, Reason = status == "pass" ? "" : reason, Kind = kind, Outputs = outputs, Bytes = bytes, OutputSHA = sha,
                    Verification = "existing-verified-manifest:export-full-row-manifest-2026-12-16.tsv", Ms = ms, Source = "export-full-row-manifest-2026-12-16.tsv" };
                SetExport(export, rid, ei, true);
                PreviewInfo pi = new PreviewInfo { Status = status, Reason = status == "pass" ? "" : reason,
                    Kind = fam == "minimap" ? "minimap-obg-render" : fam == "script" ? "script-panel-table" : fam == "sprite" ? "sprite-render"
                        : fam == "battle-action" ? "battle-action-panel-table" : fam == "event-script" ? "event-script-panel-table" : "collision-view-render",
                    Outputs = status == "pass" ? outputs : 0, OutputSHA = status == "pass" ? sha : "", Ms = ms, RunID = "existing-2026-12-16",
                    Source = "export-full-row-manifest-2026-12-16.tsv" };
                SetPreview(preview, rid, pi, true);
            }

            // Gap-closure manifest: animation, cell, cell-animation, movie, audio.
            Dictionary<string, string> fileSourceById = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            List<Dictionary<string, string>> fileRows = ReadTables(workspaceFilesCsv);
            foreach (Dictionary<string, string> fr in fileRows) fileSourceById[F(fr, "id")] = F(fr, "source");
            List<Dictionary<string, string>> gapRows = ReadTables(Path.Combine(workbench, "export-gap-closure-manifest-2026-12-16.tsv"));
            foreach (Dictionary<string, string> r in gapRows)
            {
                string fam = F(r, "family");
                string rid;
                if (fam == "cell" || fam == "cell-animation")
                {
                    string identity = F(r, "identity");
                    string path;
                    if (identity.StartsWith("UNPACKED/", StringComparison.Ordinal)) path = identity.Substring(9);
                    else
                    {
                        string[] parts = identity.Split('/');
                        if (parts.Length < 5 || parts[0] != "TEXTURE_2D" || parts[1] != "pac") throw new InvalidDataException("gap cell identity shape: " + identity);
                        string src;
                        if (!fileSourceById.TryGetValue(parts[2], out src)) throw new InvalidDataException("gap cell package missing from files.csv: " + parts[2]);
                        src = (src ?? "").Replace('\\', '/');
                        if (src.StartsWith("data/", StringComparison.Ordinal)) src = "data/data/" + src.Substring(5);
                        src = src.Replace(" > ", "!");
                        path = src + "!" + parts[4];
                    }
                    if (!byPath.TryGetValue(path, out rid)) throw new InvalidDataException("gap cell path not in inventory: " + path);
                }
                else if (fam == "animation")
                {
                    if (!byPath.TryGetValue(F(r, "identity"), out rid)) throw new InvalidDataException("gap animation identity not in inventory: " + F(r, "identity"));
                }
                else if (fam == "movie" || fam == "audio")
                {
                    string key = fam + "|" + F(r, "name");
                    if (!byFamilyName.ContainsKey(key) || byFamilyName[key].Count != 1) throw new InvalidDataException("gap name is not unique: " + key);
                    rid = byFamilyName[key][0];
                }
                else throw new InvalidDataException("unexpected gap family " + fam);
                string status = F(r, "status").Trim().ToLowerInvariant();
                string reason = F(r, "reason");
                long bytes = L(r, "bytes"); long ms = L(r, "ms"); string sha = F(r, "sha256");
                string kind = fam == "animation" ? "animation-frame-png" : fam == "cell" ? "cell-frame-png" : fam == "cell-animation" ? "cell-animation-frame-png"
                    : fam == "movie" ? "mods-mp4" : "sdat-wav-one-sequence";
                SetExport(export, rid, new ExportInfo { Status = status, Reason = status == "pass" ? "" : reason, Kind = kind, Outputs = 1, Bytes = bytes, OutputSHA = sha,
                    Verification = "existing-verified-manifest:export-gap-closure-manifest-2026-12-16.tsv", Ms = ms, Source = "export-gap-closure-manifest-2026-12-16.tsv" }, true);
                if (fam == "animation" || fam == "cell" || fam == "cell-animation")
                    SetPreview(preview, rid, new PreviewInfo { Status = status, Reason = status == "pass" ? "" : reason,
                        Kind = fam == "animation" ? "animation-frame-preview-render" : fam == "cell" ? "nitro-cell-view-render" : "nitro-cell-animation-render",
                        Outputs = status == "pass" ? 1 : 0, OutputSHA = status == "pass" ? sha : "", Ms = ms, RunID = "existing-2026-12-16",
                        Source = "export-gap-closure-manifest-2026-12-16.tsv" }, true);
                else
                    SetPreview(preview, rid, new PreviewInfo { Status = "refused", Reason = DefaultNoEvidenceReason(byId[rid]), Kind = fam + "-preview-not-row-measured", Ms = ms,
                        RunID = "agent2-2026-12-18", Source = "agent2-no-evidence" }, true);
            }

            // Texture, model and typed numeric manifests.
            foreach (Dictionary<string, string> r in ReadTables(Path.Combine(workbench, "export-texture-full-manifest-2026-12-16.tsv")))
            {
                string rid;
                if (!byPath.TryGetValue(F(r, "identity"), out rid)) throw new InvalidDataException("texture identity not in inventory: " + F(r, "identity"));
                string status = F(r, "status").Trim().ToLowerInvariant(); string reason = F(r, "reason");
                int outputs = I(r, "png_count"); long bytes = L(r, "bytes"); long ms = L(r, "ms"); string sha = F(r, "sha256");
                SetExport(export, rid, new ExportInfo { Status = status, Reason = status == "pass" ? "" : reason, Kind = "texture-png-decode-export", Outputs = outputs, Bytes = bytes, OutputSHA = sha,
                    Verification = "existing-verified-manifest:export-texture-full-manifest-2026-12-16.tsv", Ms = ms, Source = "export-texture-full-manifest-2026-12-16.tsv" }, true);
                SetPreview(preview, rid, new PreviewInfo { Status = status, Reason = status == "pass" ? "" : reason, Kind = "texture-catalog-png-render", Outputs = outputs,
                    OutputSHA = status == "pass" ? sha : "", Ms = ms, RunID = "existing-2026-12-16", Source = "export-texture-full-manifest-2026-12-16.tsv" }, true);
            }
            foreach (Dictionary<string, string> r in ReadTables(Path.Combine(workbench, "export-model-full-manifest-2026-12-16.tsv")))
            {
                string rid;
                if (!byPath.TryGetValue(F(r, "identity"), out rid)) throw new InvalidDataException("model identity not in inventory: " + F(r, "identity"));
                string status = F(r, "status").Trim().ToLowerInvariant(); string reason = F(r, "reason");
                long bytes = L(r, "bytes"); long ms = L(r, "ms"); string sha = F(r, "sha256");
                SetExport(export, rid, new ExportInfo { Status = status, Reason = status == "pass" ? "" : reason, Kind = "gltf-export", Outputs = status == "pass" ? 1 : 0, Bytes = bytes, OutputSHA = sha,
                    Verification = "existing-verified-manifest:export-model-full-manifest-2026-12-16.tsv", Ms = ms, Source = "export-model-full-manifest-2026-12-16.tsv" }, true);
            }

            // New real-ROM probe rows: highest precedence.
            int probeFiles = 0, probeRows = 0;
            string[] probeFileNames = Directory.GetFiles(probeDir, "agent2-*.csv").OrderBy(delegate(string p) { return p; }, StringComparer.Ordinal).ToArray();
            foreach (string file in probeFileNames)
            {
                string leaf = Path.GetFileName(file);
                if (leaf.StartsWith("agent2-run", StringComparison.Ordinal)) continue;
                List<Dictionary<string, string>> rows = ReadTables(file);
                if (rows.Count == 0 || !rows[0].ContainsKey("preview_status") || !rows[0].ContainsKey("export_status")) continue;
                probeFiles++;
                foreach (Dictionary<string, string> r in rows)
                {
                    string rid = F(r, "resource_id");
                    if (!byId.ContainsKey(rid)) throw new InvalidDataException("probe resource_id not in inventory: " + rid + " from " + leaf);
                    Dqix.Working.DqixInventoryRow inv = byId[rid];
                    string sha = F(r, "content_sha256");
                    if (sha.Length > 0 && !String.Equals(sha, inv.SHA256, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("probe content_sha256 mismatch for " + rid);
                    string pStatus = F(r, "preview_status").Trim().ToLowerInvariant();
                    string eStatus = F(r, "export_status").Trim().ToLowerInvariant();
                    if (pStatus != "pass" && pStatus != "refused" && pStatus != "fail") throw new InvalidDataException("probe preview status invalid: " + pStatus);
                    if (eStatus != "pass" && eStatus != "refused" && eStatus != "fail") throw new InvalidDataException("probe export status invalid: " + eStatus);
                    string eSha = F(r, "output_sha256");
                    SetPreview(preview, rid, new PreviewInfo { Status = pStatus, Reason = pStatus == "pass" ? "" : F(r, "preview_reason"), Kind = F(r, "preview_kind"),
                        Outputs = I(r, "preview_outputs"), OutputSHA = (pStatus == "pass" && eStatus == "pass" ? eSha : ""), Ms = L(r, "elapsed_ms"),
                        RunID = runId, Source = leaf }, true);
                    SetExport(export, rid, new ExportInfo { Status = eStatus, Reason = eStatus == "pass" ? "" : F(r, "export_reason"), Kind = F(r, "export_kind"),
                        Outputs = I(r, "export_outputs"), Bytes = L(r, "output_bytes"), OutputSHA = eStatus == "pass" ? eSha : "",
                        Verification = eStatus == "pass" ? F(r, "verification_mode") : "", Ms = L(r, "elapsed_ms"), RunID = runId, Source = leaf }, true);
                    probeRows++;
                }
            }

            // Fill remaining rows with named refusals so every occurrence has one row.
            foreach (Dqix.Working.DqixInventoryRow row in entries)
            {
                string rid = row.ResourceId;
                if (!export.ContainsKey(rid))
                    SetExport(export, rid, new ExportInfo { Status = "refused", Reason = DefaultNoEvidenceReason(row), Kind = "no-row-export-in-this-pass", RunID = "agent2-2026-12-18", Source = "agent2-no-evidence" }, false);
                if (!preview.ContainsKey(rid))
                    SetPreview(preview, rid, new PreviewInfo { Status = "refused", Reason = DefaultNoEvidenceReason(row), Kind = "no-row-preview-in-this-pass", RunID = "agent2-2026-12-18", Source = "agent2-no-evidence" }, false);
            }
            if (preview.Count != entries.Count || export.Count != entries.Count) throw new InvalidDataException("manifest counts do not cover every occurrence: preview=" + preview.Count + " export=" + export.Count);

            string previewHeader = "resource_id,content_sha256,status,reason,original_path,family,viewer_target,scope,preview_kind,output_count,output_sha256,inventory_sha256,code_commit,exe_sha256,run_id,elapsed_ms";
            string exportHeader = "resource_id,source_sha256,status,reason,original_path,family,export_kind,output_count,output_bytes,output_sha256,verification_mode,inventory_sha256,code_commit,exe_sha256,run_id,elapsed_ms";
            StringBuilder pc = new StringBuilder(); pc.AppendLine(previewHeader);
            StringBuilder ec = new StringBuilder(); ec.AppendLine(exportHeader);
            int previewPass = 0, previewRefused = 0, previewFail = 0, exportPass = 0, exportRefused = 0, exportFail = 0;
            foreach (Dqix.Working.DqixInventoryRow row in entries)
            {
                string rid = row.ResourceId;
                PreviewInfo p = preview[rid];
                if (p.Status == "pass") previewPass++; else if (p.Status == "refused") previewRefused++; else previewFail++;
                pc.Append(String.Join(",", new string[] { Csv(rid), Csv(row.SHA256), Csv(p.Status), Csv(p.Status == "pass" ? "" : p.Reason), Csv(row.OriginalPath),
                    Csv(row.ResourceCategory), Csv(ViewerTarget(row)), "full_row", Csv(p.Kind), Csv(p.Outputs), Csv(p.OutputSHA), Csv(inventorySha), Csv(codeCommit), "", Csv(p.RunID), Csv(p.Ms) })).Append('\n');
                ExportInfo e = export[rid];
                if (e.Status == "pass") exportPass++; else if (e.Status == "refused") exportRefused++; else exportFail++;
                ec.Append(String.Join(",", new string[] { Csv(rid), Csv(row.SHA256), Csv(e.Status), Csv(e.Status == "pass" ? "" : e.Reason), Csv(row.OriginalPath),
                    Csv(row.ResourceCategory), Csv(e.Kind), Csv(e.Outputs), Csv(e.Bytes), Csv(e.OutputSHA), Csv(e.Verification), Csv(inventorySha), Csv(codeCommit), "", Csv(e.RunID), Csv(e.Ms) })).Append('\n');
            }
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPreview)));
            File.WriteAllText(outPreview, pc.ToString(), new UTF8Encoding(false));
            File.WriteAllText(outExport, ec.ToString(), new UTF8Encoding(false));
            string summary = "{\"Rows\":" + entries.Count + ",\"PreviewPass\":" + previewPass + ",\"PreviewRefused\":" + previewRefused + ",\"PreviewFail\":" + previewFail
                + ",\"ExportPass\":" + exportPass + ",\"ExportRefused\":" + exportRefused + ",\"ExportFail\":" + exportFail
                + ",\"ProbeFiles\":" + probeFiles + ",\"ProbeRows\":" + probeRows + ",\"CodeCommit\":\"" + codeCommit + "\",\"RunId\":\"" + runId + "\"}";
            File.WriteAllText(outPreview + ".summary.json", summary, new UTF8Encoding(false));
            File.WriteAllText(outExport + ".summary.json", summary, new UTF8Encoding(false));
            Console.WriteLine(summary);
            return summary;
        }
    }
}
