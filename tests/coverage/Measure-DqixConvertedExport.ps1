<# .SYNOPSIS
Measures the common-format converted-export state of the canonical coverage ledger.

.DESCRIPTION
Applies Jay's converted-export definition settled on 2026-12-23 04:50 to the
104,031-row canonical coverage ledger:

  The converted export expectation is that the file type is exported instantly
  to a popular file format. For example, any MIDI sequence must export directly
  to a format that a separate, unrelated third-party MIDI editor can open. This
  concept applies to all filetypes.

A row counts as converted-export capable only when the app writes a file that
a common third-party tool can open: images to PNG, models to glTF/GLB/OBJ,
audio to WAV/MIDI, movies to MP4, and tables and text to CSV/JSON/TXT. A raw
copy of the stored bytes never counts. A rendered PNG of a table or a preview
screenshot is not a converted export for a table or model row.

The script writes one new ledger column, converted_export_common_format, with
values yes, no, not_run or not_applicable. It does not change any existing
field or count. With -RewriteLedger it rewrites the ledger CSV in place,
inserting the column after converted_export. Without that switch it only reads
the ledger and writes the measurement report.

A family with an exporter in the app code but no per-row full run is not_run.
A family with no qualifying exporter is no. A gap row with no resource file is
not_applicable.

.PARAMETER LedgerPath
Canonical ledger CSV. Default docs/workbench/coverage-ledger.csv.

.PARAMETER MeasurementMarkdownPath
Markdown measurement report. Default
docs/workbench/converted-export-measurement-2026-12-23.md.

.PARAMETER MeasurementCsvPath
Per-family measurement CSV. Default
docs/workbench/converted-export-measurement-2026-12-23.csv.

.PARAMETER RewriteLedger
Insert or replace the converted_export_common_format column in the ledger.
#>
[CmdletBinding()]
param(
    [string]$LedgerPath = '',
    [string]$MeasurementMarkdownPath = '',
    [string]$MeasurementCsvPath = '',
    [string]$SoundManifestPath = '',
    [string]$AudioProofPath = '',
    [string]$PackageManifestPath = '',
    [string]$DataTableCommonManifestPath = '',
    [string]$TextureMemberManifestPath = '',
    [string]$CompletionManifestPath = '',
    [string]$CovGapsManifestPath = '',
    [string]$RemainingManifestPath = '',
    [string]$SummaryJsonPath = '',
    [string]$SummaryMarkdownPath = '',
    [switch]$RewriteLedger,
    [switch]$UpdateSummary
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$RepoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$Workbench = Join-Path $RepoRoot 'docs\workbench'
if ([string]::IsNullOrWhiteSpace($LedgerPath)) { $LedgerPath = Join-Path $Workbench 'coverage-ledger.csv' }
if ([string]::IsNullOrWhiteSpace($MeasurementMarkdownPath)) { $MeasurementMarkdownPath = Join-Path $Workbench 'converted-export-measurement-2026-12-23.md' }
if ([string]::IsNullOrWhiteSpace($MeasurementCsvPath)) { $MeasurementCsvPath = Join-Path $Workbench 'converted-export-measurement-2026-12-23.csv' }
if ([string]::IsNullOrWhiteSpace($SoundManifestPath)) { $SoundManifestPath = Join-Path $Workbench 'export-sound-common-format-manifest-2026-12-23.tsv' }
if ([string]::IsNullOrWhiteSpace($AudioProofPath)) { $AudioProofPath = Join-Path $Workbench 'export-sound-common-format-audio-proof-2026-12-23.tsv' }
if ([string]::IsNullOrWhiteSpace($PackageManifestPath)) { $PackageManifestPath = Join-Path $Workbench 'export-package-common-format-manifest-2026-12-23.tsv' }
if ([string]::IsNullOrWhiteSpace($DataTableCommonManifestPath)) { $DataTableCommonManifestPath = Join-Path $Workbench 'export-data-table-common-format-manifest-2026-12-23.tsv' }
if ([string]::IsNullOrWhiteSpace($TextureMemberManifestPath)) { $TextureMemberManifestPath = Join-Path $Workbench 'export-texture-member-common-format-manifest-2026-12-23.tsv' }
if ([string]::IsNullOrWhiteSpace($CompletionManifestPath)) { $CompletionManifestPath = Join-Path $Workbench 'export-coverage-completion-manifest-2026-12-23.tsv' }
if ([string]::IsNullOrWhiteSpace($CovGapsManifestPath)) { $CovGapsManifestPath = Join-Path $Workbench 'export-cov-gaps-common-format-manifest-2026-12-25.tsv' }
if ([string]::IsNullOrWhiteSpace($RemainingManifestPath)) { $RemainingManifestPath = Join-Path $Workbench 'export-remaining-families-manifest-2026-12-25.tsv' }
if ([string]::IsNullOrWhiteSpace($SummaryJsonPath)) { $SummaryJsonPath = Join-Path $Workbench 'coverage-ledger-summary.json' }
if ([string]::IsNullOrWhiteSpace($SummaryMarkdownPath)) { $SummaryMarkdownPath = Join-Path $Workbench 'coverage-ledger-summary.md' }

$ColumnName = 'converted_export_common_format'

$Targets = [ordered]@{
    'animation'       = @{ Target='glTF animation (.gltf/.glb) or PNG/JPEG frame and JSON clip'; Today='PNG frame and clip JSON export exists (DqixAnimationFrameExport, DqixModelClipActions.Export)'; Note='14 map BTA0 clips pass clip JSON (stored u16 frames > 4096, decoded by native SDK MAT sampler); 5 empty PAT0 clips stay refused' }
    'audio'           = @{ Target='MIDI (.mid) or WAV'; Today='Standard MIDI type 1 export for every used SSEQ sequence and WAV export for every stream/sample exist (DqixMidiExport, DqixAudioBrowser)'; Note='3 SDAT archives: 1,964 MIDI sequences and 2,104 WAV parts proved with independent readers' }
    'battle-action'   = @{ Target='CSV/JSON/TXT'; Today='CSV and JSON of every decoded record exist (DqixBattleActionPreviewPanel.ExportCsvTo/ExportJsonTo)'; Note='1,011 of 1,011 rows pass; Python csv/json checks' }
    'cell'            = @{ Target='PNG frame'; Today='PNG frame export exists (DqixViewerExports.ExportCellFrame)'; Note='10 rows are named refusals' }
    'cell-animation'  = @{ Target='PNG frames'; Today='PNG frame export exists'; Note='108 of 108 pass' }
    'code'            = @{ Target='Lossless C source byte array (.c)'; Today='Lossless C source byte array per row exists (DqixCovGapExports.ExportCodeArray); not disassembly'; Note='42 of 42 pass: header/FAT/FNT/ARM9/ARM7/overlay table and 35 overlays; raw bytes exact; VS Code 1.139.1 opened sample; proof export-remaining-families-manifest-2026-12-25.tsv' }
    'collision'       = @{ Target='glTF/OBJ geometry'; Today='Wavefront OBJ of every decoded world-space triangle exists (DqixCollision.ExportObjTo)'; Note='1,178 of 1,178 rows pass; Python OBJ index/finite check' }
    'data-table'      = @{ Target='CSV/JSON/TXT'; Today='CSV/JSON exists for 224 text rows, 19 typed numeric rows and 46 of the 60 open parsed NAT rows (DqixNatPreviewPanel; Microsoft Excel 16.0 and Python 3.11 csv/json proof)'; Note='14 open rows stay named refusals with exact ROM reasons (5 enchab, 5 itemdt, 1 itemdt_b_es, 1 itemdt_def, 1 mons_info2, 1 verinfo)' }
    'effect-table'    = @{ Target='CSV/JSON/TXT'; Today='CSV and JSON with typed Track/Index/Frame columns plus raw export exist (DqixBeffPreviewPanel)'; Note='107 of 107 BEFF rows proved with independent CSV/JSON/raw checks' }
    'event-script'    = @{ Target='JSON/TXT'; Today='JSON and TXT of every decoded SB2 instruction exist (DqixEventScriptPreviewPanel.ExportJsonTo/ExportTextTo)'; Note='736 of 736 rows pass; Python json/line checks' }
    'font'            = @{ Target='PNG glyph masks or BMFont/TTF'; Today='PNG occupancy sheet of every MES glyph exists (DqixMesFont.ExportPngTo/DqixMesFontPanel); game-font banks export the PNG sheet folder'; Note='24 of 25 MES rows pass; font12eventP.mes declares 0 glyphs and is a named refusal' }
    'map'             = @{ Target='glTF/OBJ scene geometry'; Today='glTF 2.0 scene plus bin and texture images exists (DqixMapGeometryExport.ExportScene); map rows map to their area scene'; Note='657 of 667 rows pass (O00/O01 map to O00a/O00b and O01a/O01b); 10 named refusals (2 no visible geometry, 8 missing shared texture bank)' }
    'minimap'         = @{ Target='PNG'; Today='PNG export exists (DqixViewerExports.ExportMinimap)'; Note='268 of 268 pass' }
    'minimap-manifest'= @{ Target='JSON/CSV/TXT'; Today='none'; Note='3 rows (2 MBK, 1 MAP) stay refused: no proved MBK/MAP layout; raw GPC2 members' }
    'model'           = @{ Target='glTF/GLB/OBJ'; Today='glTF/GLB and OBJ export exists (DqixGltfExport, DqixNsbmdExport)'; Note='1 row is a named dictionary refusal' }
    'movie'           = @{ Target='MP4'; Today='MP4 export exists (DqixMovieTools.ExportMp4)'; Note='6 of 6 pass' }
    'package'         = @{ Target='ZIP archive of member files plus manifest.json (stored, UTF-8 names)'; Today='DqixPackageZip writes a stored ZIP of the decoded member files plus manifest.json (DqixPackagePanel, archive browser, All Files page); raw package copy stays separate'; Note='8,191 rows pass (all 8,189 preview-passing rows plus 2 GPC1 rows); 2 zero-member GPC2 rows are named refusals; every ZIP opened with .NET ZipFile and 7-Zip' }
    'rom-region'      = @{ Target='PNG icon and UTF-16LE title TXT'; Today='Standard 2,112-byte NDS banner exports 32x32 PNG icon and six-title TXT (DqixCovGapExports.ExportBanner)'; Note='1 of 1 pass; CRC16 verified; GIMP 2.10.32 loaded PNG, VS Code 1.139.1 opened TXT; proof export-remaining-families-manifest-2026-12-25.tsv' }
    'screen-layer'    = @{ Target='CSV/JSON/TXT layer table'; Today='CSV/JSON/TXT layer rows exist (DqixScreenLayerPreview.Read + DqixCovGapExports.ExportScreenLayer)'; Note='38 of 38 rows pass (14 unique LI5 payloads, 3 files each); proof manifest export-cov-gaps-common-format-manifest-2026-12-25.tsv' }
    'script'          = @{ Target='JSON/TXT disassembly'; Today='JSON and TXT of every decoded script instruction exist (DqixScriptPreviewPanel.ExportJsonTo/ExportTextTo); DAT rows export CSV and JSON (DqixScriptDatPreviewPanel)'; Note='1,068 of 1,068 rows pass (1,055 script tables JSON/TXT; 13 DAT CSV/JSON)' }
    'sound-defines'   = @{ Target='CSV/JSON/TXT'; Today='CSV and JSON with typed line/value/duplicate/occurrences columns plus raw export exist (DqixSoundDefinesPreviewPanel)'; Note='3 #def rows proved; sound_data.sadl refused (no #def header) and stays no' }
    'sprite'          = @{ Target='PNG frames or animated GIF'; Today='PNG frame and animated GIF export exists'; Note='1,526 of 1,526 pass' }
    'text'            = @{ Target='TXT/JSON/CSV'; Today='DQIX text tables TXT/JSON/CSV, NAT string banks TXT/JSON/CSV and MES glyph PNG+JSON exist (DqixCovGapExports.ExportText/ExportNatString/ExportMes)'; Note='1,435 of 1,452 gap rows pass (657 LZ10 text tables, 290 NAT string banks, 488 MES fonts); 17 named refusals remain (16 zero-glyph MES rows sharing one payload, 1 utility.bin)' }
    'texture'         = @{ Target='PNG'; Today='PNG export exists (DqixTextureExport.Export)'; Note='1,495 of 1,495 pass' }
    'texture-member'  = @{ Target='BCFG: CSV/JSON/TXT; image members: PNG'; Today='Texture members export PNG and BCFG clip lists export CSV/JSON (DqixTextureMember, BCFG clip export, DqixCovGapExports.ExportBcfg/TryExportScreen/TryExportTile/TryExportNcgr)'; Note='5,194 pass: 4,820 prior proof plus 126 LZ10 BCFG clip lists, 135 BNSC PNG tiles from unique tile-index fit and strict palette pairing, 12 BNCG sheets with screen-proved palette banks, and 101 NCGR OBJ sprite-cell PNG sets from unique PAC NCER/NCLR pairing where NCER OAM cells cover all tiles and use only present NCLR banks; 415 named refusals remain: 123 NCGR OBJ pairing/OAM/coverage, 156 BNSC pairing/palette, 136 BNCG palette/bank unproven' }
    'unknown'         = @{ Target='JSON/TXT metadata; tdata CSV/JSON'; Today='BATS script JSON/TXT, three loose BIN tables CSV/JSON, four game-font bank PNG sheets (DqixGameFont.ExportSheet), and 75 tdata sections CSV/JSON (DqixCovGapExports.ExportTdata)'; Note='586 pass (511 prior + 75 tdata); 260 refused (250 headered 16-byte placeholders, 10 tdata sections 14/15 with no proved layout); 265 .svn rows are not_applicable version-control metadata by rule svn-metadata; proof export-remaining-families-manifest-2026-12-25.tsv' }
    'unreferenced'    = @{ Target='none (gap row, no source file)'; Today='not applicable'; Note='no file to export' }
}

$famOrder = @('animation','audio','battle-action','cell','cell-animation','code','collision','data-table','effect-table','event-script','font','map','minimap','minimap-manifest','model','movie','package','rom-region','screen-layer','script','sound-defines','sprite','text','texture','texture-member','unknown','unreferenced')
$recordedQualifying = @('animation','audio','cell','cell-animation','effect-table','minimap','model','movie','sound-defines','sprite','text','texture')

Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

public static class DqixConvertedExportMeasure
{
    static string[] ParseCsvLine(string line)
    {
        var fields = new List<string>();
        var sb = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (quoted)
            {
                if (c == '"')
                {
                    if (i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                    else quoted = false;
                }
                else sb.Append(c);
            }
            else if (c == '"' && sb.Length == 0) quoted = true;
            else if (c == ',') { fields.Add(sb.ToString()); sb.Length = 0; }
            else sb.Append(c);
        }
        fields.Add(sb.ToString());
        return fields.ToArray();
    }

    static string Quote(string value)
    {
        if (value == null) return "";
        if (value.IndexOfAny(new char[] { ',', '"', '\r', '\n' }) < 0) return value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    static void ReadManifest(string path, Dictionary<string, string> table)
    {
        if (!File.Exists(path)) throw new IOException("missing manifest: " + path);
        using (var reader = new StreamReader(path, Encoding.UTF8))
        {
            string headerLine = reader.ReadLine();
            if (headerLine == null) throw new IOException("empty manifest: " + path);
            if (headerLine.Length > 0 && headerLine[0] == '\uFEFF') headerLine = headerLine.Substring(1);
            string[] header = headerLine.Split('\t');
            int pathAt = Array.IndexOf(header, "path");
            if (pathAt < 0) pathAt = Array.IndexOf(header, "original_path");
            int statusAt = Array.IndexOf(header, "status");
            if (pathAt < 0 || statusAt < 0) throw new IOException("manifest lacks path/status: " + path);
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                if (line.Length == 0) continue;
                string[] cells = line.Split('\t');
                string p = pathAt < cells.Length ? cells[pathAt] : "";
                string st = statusAt < cells.Length ? cells[statusAt].Trim().ToLowerInvariant() : "";
                if (st == "pass") table[p] = "yes";
                else if (!table.ContainsKey(p)) table[p] = "no";
            }
        }
    }

    static void ReadSoundManifest(string path, Dictionary<string, string> table)
    {
        if (!File.Exists(path)) throw new IOException("missing manifest: " + path);
        using (var reader = new StreamReader(path, Encoding.UTF8))
        {
            string headerLine = reader.ReadLine();
            if (headerLine == null) throw new IOException("empty manifest: " + path);
            if (headerLine.Length > 0 && headerLine[0] == '\uFEFF') headerLine = headerLine.Substring(1);
            string[] header = headerLine.Split('\t');
            int pathAt = Array.IndexOf(header, "original_path");
            int statusAt = Array.IndexOf(header, "status");
            if (pathAt < 0 || statusAt < 0) throw new IOException("sound manifest lacks original_path/status: " + path);
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                if (line.Length == 0) continue;
                string[] cells = line.Split('\t');
                string p = pathAt < cells.Length ? cells[pathAt] : "";
                string st = statusAt < cells.Length ? cells[statusAt].Trim().ToLowerInvariant() : "";
                if (st == "pass") table[p] = "yes";
                else table[p] = "no";
            }
        }
    }

    static void ReadPackageManifest(string path, Dictionary<string, string> table)
    {
        if (!File.Exists(path)) throw new IOException("missing manifest: " + path);
        using (var reader = new StreamReader(path, Encoding.UTF8))
        {
            string headerLine = reader.ReadLine();
            if (headerLine == null) throw new IOException("empty manifest: " + path);
            if (headerLine.Length > 0 && headerLine[0] == '\uFEFF') headerLine = headerLine.Substring(1);
            string[] header = headerLine.Split('\t');
            int idAt = Array.IndexOf(header, "resource_id");
            int statusAt = Array.IndexOf(header, "status");
            int zipAt = Array.IndexOf(header, "zip_sha256");
            int zipReaderAt = Array.IndexOf(header, "zip_reader");
            int sevenAt = Array.IndexOf(header, "sevenzip_test");
            int childAt = Array.IndexOf(header, "child_hashes");
            if (idAt < 0 || statusAt < 0) throw new IOException("package manifest lacks resource_id/status: " + path);
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                if (line.Length == 0) continue;
                string[] cells = line.Split('\t');
                string id = idAt < cells.Length ? cells[idAt] : "";
                string st = statusAt < cells.Length ? cells[statusAt].Trim().ToLowerInvariant() : "";
                if (st == "pass")
                {
                    string sha = zipAt >= 0 && zipAt < cells.Length ? cells[zipAt].Trim().ToLowerInvariant() : "";
                    bool checks = zipReaderAt >= 0 && zipReaderAt < cells.Length && cells[zipReaderAt].Trim() == "pass"
                        && sevenAt >= 0 && sevenAt < cells.Length && cells[sevenAt].Trim() == "pass"
                        && childAt >= 0 && childAt < cells.Length && cells[childAt].Trim() == "pass"
                        && sha.Length == 64;
                    table[id] = checks ? "yes" : "no";
                }
                else if (st == "refused") table[id] = "no";
                else table[id] = "no";
            }
        }
    }

    static void ReadCompletionManifest(string path, Dictionary<string, string> table)
    {
        if (!File.Exists(path)) throw new IOException("missing manifest: " + path);
        using (var reader = new StreamReader(path, Encoding.UTF8))
        {
            string headerLine = reader.ReadLine();
            if (headerLine == null) throw new IOException("empty manifest: " + path);
            if (headerLine.Length > 0 && headerLine[0] == '\uFEFF') headerLine = headerLine.Substring(1);
            string[] header = headerLine.Split('\t');
            int idAt = Array.IndexOf(header, "resource_id");
            int statusAt = Array.IndexOf(header, "status");
            int shaAt = Array.IndexOf(header, "output_sha256");
            int verifierAt = Array.IndexOf(header, "verifier");
            int countAt = Array.IndexOf(header, "output_count");
            if (idAt < 0 || statusAt < 0) throw new IOException("completion manifest lacks resource_id/status: " + path);
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                if (line.Length == 0) continue;
                string[] cells = line.Split('\t');
                string id = idAt < cells.Length ? cells[idAt].Trim() : "";
                string st = statusAt < cells.Length ? cells[statusAt].Trim().ToLowerInvariant() : "";
                string sha = shaAt >= 0 && shaAt < cells.Length ? cells[shaAt].Trim().ToLowerInvariant() : "";
                string verifier = verifierAt >= 0 && verifierAt < cells.Length ? cells[verifierAt].Trim() : "";
                int count = 0;
                bool countOk = countAt >= 0 && countAt < cells.Length && int.TryParse(cells[countAt].Trim(), out count) && count > 0;
                bool verified = st == "pass" && sha.Length == 64 && countOk && verifier.StartsWith("python ") && verifier.EndsWith("checks pass");
                if (id.Length > 0) table[id] = verified ? "yes" : "no";
            }
        }
    }

    static void ReadRemainingManifest(string path, Dictionary<string, string> table)
    {
        if (!File.Exists(path)) throw new IOException("missing remaining-families manifest: " + path);
        using (var reader = new StreamReader(path, Encoding.UTF8))
        {
            string headerLine = reader.ReadLine();
            if (headerLine == null) throw new IOException("empty remaining-families manifest: " + path);
            if (headerLine.Length > 0 && headerLine[0] == '\uFEFF') headerLine = headerLine.Substring(1);
            string[] header = headerLine.Split('\t');
            int idAt = Array.IndexOf(header, "resource_id");
            int statusAt = Array.IndexOf(header, "status");
            int reasonAt = Array.IndexOf(header, "reason");
            int shaAt = Array.IndexOf(header, "output_sha256");
            int verifierAt = Array.IndexOf(header, "verifier");
            int countAt = Array.IndexOf(header, "output_count");
            if (idAt < 0 || statusAt < 0) throw new IOException("remaining-families manifest lacks resource_id/status: " + path);
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                if (line.Length == 0) continue;
                string[] cells = line.Split('\t');
                string id = idAt < cells.Length ? cells[idAt].Trim() : "";
                string st = statusAt < cells.Length ? cells[statusAt].Trim().ToLowerInvariant() : "";
                string reason = reasonAt >= 0 && reasonAt < cells.Length ? cells[reasonAt].Trim() : "";
                if (id.Length == 0) continue;
                if (st == "not_applicable")
                {
                    table[id] = reason.StartsWith("not_applicable:", StringComparison.OrdinalIgnoreCase) ? "not_applicable" : "no";
                }
                else if (st == "pass")
                {
                    string sha = shaAt >= 0 && shaAt < cells.Length ? cells[shaAt].Trim().ToLowerInvariant() : "";
                    string verifier = verifierAt >= 0 && verifierAt < cells.Length ? cells[verifierAt].Trim() : "";
                    int count = 0;
                    bool countOk = countAt >= 0 && countAt < cells.Length && int.TryParse(cells[countAt].Trim(), out count) && count > 0;
                    bool verified = sha.Length == 64 && countOk && verifier.StartsWith("python ") && verifier.EndsWith("checks pass");
                    table[id] = verified ? "yes" : "no";
                }
                else table[id] = "no";
            }
        }
    }

    static void ReadMemberManifest(string path, Dictionary<string, string> table)
    {
        if (!File.Exists(path)) throw new IOException("missing manifest: " + path);
        using (var reader = new StreamReader(path, Encoding.UTF8))
        {
            string headerLine = reader.ReadLine();
            if (headerLine == null) throw new IOException("empty manifest: " + path);
            if (headerLine.Length > 0 && headerLine[0] == '\uFEFF') headerLine = headerLine.Substring(1);
            string[] header = headerLine.Split('\t');
            int idAt = Array.IndexOf(header, "resource_id");
            int statusAt = Array.IndexOf(header, "status");
            int kindAt = Array.IndexOf(header, "export_kind");
            if (idAt < 0 || statusAt < 0) throw new IOException("texture-member manifest lacks resource_id/status: " + path);
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                if (line.Length == 0) continue;
                string[] cells = line.Split('\t');
                string id = idAt < cells.Length ? cells[idAt].Trim() : "";
                string st = statusAt < cells.Length ? cells[statusAt].Trim().ToLowerInvariant() : "";
                string kind = kindAt >= 0 && kindAt < cells.Length ? cells[kindAt].Trim().ToLowerInvariant() : "";
                if (st == "pass" && (kind == "png" || kind == "csv" || kind == "csv+png")) table[id] = "yes";
                else table[id] = "no";
            }
        }
    }

    public static string Run(string ledgerPath, string dataTablePath, string typedPath, string dataTableCommonPath, string textureMemberPath, string soundManifestPath, string packageManifestPath, string completionManifestPath, string covGapsManifestPath, string remainingManifestPath, string columnName, string[] recordedQualifying, string[] families, string csvPath, bool rewrite)
    {
        if (!File.Exists(ledgerPath)) throw new IOException("missing ledger: " + ledgerPath);
        var dataTable = new Dictionary<string, string>(StringComparer.Ordinal);
        ReadManifest(dataTablePath, dataTable);
        ReadManifest(typedPath, dataTable);
        ReadManifest(dataTableCommonPath, dataTable);
        var memberTable = new Dictionary<string, string>(StringComparer.Ordinal);
        ReadMemberManifest(textureMemberPath, memberTable);
        var soundTable = new Dictionary<string, string>(StringComparer.Ordinal);
        ReadSoundManifest(soundManifestPath, soundTable);
        var packageTable = new Dictionary<string, string>(StringComparer.Ordinal);
        ReadPackageManifest(packageManifestPath, packageTable);
        var completionTable = new Dictionary<string, string>(StringComparer.Ordinal);
        ReadCompletionManifest(completionManifestPath, completionTable);
        var covGapsTable = new Dictionary<string, string>(StringComparer.Ordinal);
        if (File.Exists(covGapsManifestPath)) ReadCompletionManifest(covGapsManifestPath, covGapsTable);
        var remainingTable = new Dictionary<string, string>(StringComparer.Ordinal);
        if (File.Exists(remainingManifestPath)) ReadRemainingManifest(remainingManifestPath, remainingTable);

        var qualifying = new HashSet<string>(recordedQualifying, StringComparer.Ordinal);
        string[] lines = File.ReadAllLines(ledgerPath, Encoding.UTF8);
        if (lines.Length < 2) throw new IOException("ledger has no data rows");
        string[] header = ParseCsvLine(lines[0]);
        int iConv = Array.IndexOf(header, "converted_export");
        int iFam = Array.IndexOf(header, "family");
        int iNonGap = Array.IndexOf(header, "non_gap");
        int iPreview = Array.IndexOf(header, "preview");
        int iPath = Array.IndexOf(header, "original_path");
        int iRid = Array.IndexOf(header, "resource_id");
        if (iConv < 0 || iFam < 0 || iNonGap < 0 || iPreview < 0 || iPath < 0 || iRid < 0) throw new IOException("ledger header lacks required columns");
        int existingAt = Array.IndexOf(header, columnName);
        bool existingColumn = existingAt >= 0;
        int insertAt = existingColumn ? existingAt : iConv + 1;
        var newHeader = new List<string>();
        if (existingColumn)
        {
            newHeader.AddRange(header);
        }
        else
        {
            for (int i = 0; i < header.Length; i++)
            {
                if (i == insertAt) newHeader.Add(columnName);
                newHeader.Add(header[i]);
            }
            if (insertAt == header.Length) newHeader.Add(columnName);
        }

        var famOrderMap = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < families.Length; i++) famOrderMap[families[i]] = i;
        int nf = families.Length;
        int[] rows = new int[nf], nonGap = new int[nf], previewYes = new int[nf], yes = new int[nf], no = new int[nf], notRun = new int[nf], na = new int[nf], previewNoExport = new int[nf], naNg = new int[nf];
        var outLines = rewrite ? new List<string>(lines.Length) : null;
        if (rewrite) outLines.Add(string.Join(",", Array.ConvertAll(newHeader.ToArray(), delegate(string s) { return Quote(s); })));

        for (int li = 1; li < lines.Length; li++)
        {
            string line = lines[li];
            if (line.Length == 0) continue;
            string[] f = ParseCsvLine(line);
            string fam = iFam < f.Length ? f[iFam] : "";
            string val;
            string rowRid = iRid < f.Length ? f[iRid] : "";
            if (fam == "unreferenced") val = "not_applicable";
            else if (covGapsTable.ContainsKey(rowRid)) val = covGapsTable[rowRid];
            else if (remainingTable.ContainsKey(rowRid)) val = remainingTable[rowRid];
            else if (completionTable.ContainsKey(rowRid)) val = completionTable[rowRid];
            else if (fam == "data-table")
            {
                string p = iPath < f.Length ? f[iPath] : "";
                val = dataTable.ContainsKey(p) ? dataTable[p] : "no";
            }
            else if (fam == "package")
            {
                string rid = iRid < f.Length ? f[iRid] : "";
                val = packageTable.ContainsKey(rid) ? packageTable[rid] : "no";
            }
            else if (fam == "texture-member")
            {
                string rid = iRid < f.Length ? f[iRid] : "";
                val = memberTable.ContainsKey(rid) ? memberTable[rid] : "no";
            }
            else if (qualifying.Contains(fam))
            {
                string p = iPath < f.Length ? f[iPath] : "";
                if (soundTable.ContainsKey(p)) val = soundTable[p];
                else
                {
                    string old = iConv < f.Length ? f[iConv] : "";
                    val = old == "yes" ? "yes" : "no";
                }
            }
            else val = "no";

            if (rewrite)
            {
                var outFields = new List<string>(newHeader.Count);
                for (int i = 0; i < newHeader.Count; i++)
                {
                    if (i == insertAt) outFields.Add(val);
                    else
                    {
                        int src = existingColumn ? i : (i < insertAt ? i : i - 1);
                        outFields.Add(Quote(src < f.Length ? f[src] : ""));
                    }
                }
                outLines.Add(string.Join(",", outFields.ToArray()));
            }

            int fi = famOrderMap.ContainsKey(fam) ? famOrderMap[fam] : -1;
            if (fi < 0) continue;
            rows[fi]++;
            bool isNonGap = iNonGap < f.Length && f[iNonGap] == "1";
            if (isNonGap) nonGap[fi]++;
            if (iPreview < f.Length && f[iPreview] == "yes") { previewYes[fi]++; if (val != "yes") previewNoExport[fi]++; }
            if (val == "yes") yes[fi]++;
            else if (val == "no") no[fi]++;
            else if (val == "not_run") notRun[fi]++;
            else { na[fi]++; if (isNonGap) naNg[fi]++; }
        }

        if (rewrite)
        {
            using (var writer = new StreamWriter(ledgerPath, false, new UTF8Encoding(false)))
            {
                foreach (string l in outLines) writer.WriteLine(l);
            }
        }

        var csv = new StringBuilder();
        csv.AppendLine("family,rows,non_gap,preview_yes,converted_export_common_format_yes,converted_export_common_format_no,converted_export_common_format_not_run,converted_export_common_format_not_applicable");
        for (int i = 0; i < nf; i++)
            csv.AppendLine(families[i] + "," + rows[i] + "," + nonGap[i] + "," + previewYes[i] + "," + yes[i] + "," + no[i] + "," + notRun[i] + "," + na[i]);
        File.WriteAllText(csvPath, csv.ToString(), new UTF8Encoding(false));

        var stats = new StringBuilder();
        for (int i = 0; i < nf; i++)
            stats.AppendLine(families[i] + "\t" + rows[i] + "\t" + nonGap[i] + "\t" + previewYes[i] + "\t" + yes[i] + "\t" + no[i] + "\t" + notRun[i] + "\t" + na[i] + "\t" + previewNoExport[i] + "\t" + naNg[i]);
        return stats.ToString();
    }
}
"@

$statsText = [DqixConvertedExportMeasure]::Run($LedgerPath, (Join-Path $Workbench 'export-data-table-manifest-2026-12-16.tsv'), (Join-Path $Workbench 'export-typed-numeric-full-manifest-2026-12-16.tsv'), $DataTableCommonManifestPath, $TextureMemberManifestPath, $SoundManifestPath, $PackageManifestPath, $CompletionManifestPath, $CovGapsManifestPath, $RemainingManifestPath, $ColumnName, $recordedQualifying, $famOrder, $MeasurementCsvPath, [bool]$RewriteLedger)
$famStats = @{}
foreach ($line in ($statsText -split "`r?`n")) {
    if ([string]::IsNullOrWhiteSpace($line)) { continue }
    $c = $line.Split("`t")
    $famStats[$c[0]] = @{ Rows=[int]$c[1]; NonGap=[int]$c[2]; PreviewYes=[int]$c[3]; Yes=[int]$c[4]; No=[int]$c[5]; NotRun=[int]$c[6]; NotApplicable=[int]$c[7]; PreviewNoExport=[int]$c[8]; NotApplicableNonGap=[int]$c[9] }
}
$totYes = 0; $totNo = 0; $totNotRun = 0; $totNotApplicable = 0; $totNaNg = 0
foreach ($f in $famOrder) {
    $s = $famStats[$f]
    $totYes += $s.Yes; $totNo += $s.No; $totNotRun += $s.NotRun; $totNotApplicable += $s.NotApplicable; $totNaNg += $s.NotApplicableNonGap
}

# Write measurement Markdown.
$md = New-Object System.Text.StringBuilder
[void]$md.AppendLine('# Converted export measurement (common file format)')
[void]$md.AppendLine('')
[void]$md.AppendLine('Date: 2026-12-23. Branch `work/q3i-ledger-recording`. Version 0.8.0.')
[void]$md.AppendLine('')
[void]$md.AppendLine('Generated by `tests/coverage/Measure-DqixConvertedExport.ps1` from the canonical 104,031-row')
[void]$md.AppendLine('ledger `docs/workbench/coverage-ledger.csv`, the committed per-row export manifests and the app')
[void]$md.AppendLine('export code. Existing ledger columns and counts were not changed; the new common-format column is')
[void]$md.AppendLine('the only ledger change. Sound common-format exporters and their independent proof were added on')
[void]$md.AppendLine('2026-12-23 for `audio`, `effect-table` and `sound-defines`; package common-format ZIP exports')
[void]$md.AppendLine('and their real-ROM proof were added on 2026-12-23 for `package` rows; data-table CSV/JSON')
[void]$md.AppendLine('for 46 open parsed rows, and texture-member PNG and BCFG clip-list exports, were recorded on')
[void]$md.AppendLine('2026-12-23. Coverage-completion common-format exports and named refusals for battle-action,')
[void]$md.AppendLine('collision, event-script, script, unknown, map and font were proved on the real ROM on 2026-12-23.')
[void]$md.AppendLine('')
[void]$md.AppendLine('## Definition (Jay, settled 2026-12-23 04:50)')
[void]$md.AppendLine('')
[void]$md.AppendLine('> "the converted export expectation is that the file type is exported instantly to a popular file')
[void]$md.AppendLine('> format. for instance, any midi sequences should have the ability to export directly to a format')
[void]$md.AppendLine('> that can open in a separate, unrelated 3rd party midi editor. This concept applies to all filetypes."')
[void]$md.AppendLine('')
[void]$md.AppendLine('For example, any MIDI sequence must export directly to a format that a separate, unrelated')
[void]$md.AppendLine('third-party MIDI editor can open. A row counts as converted-export capable only when the app')
[void]$md.AppendLine('writes a file a common third-party tool can open: images to PNG, models to glTF/GLB/OBJ, audio')
[void]$md.AppendLine('to WAV/MIDI, movies to MP4, and tables and text to CSV/JSON/TXT. Raw-copy export of the stored')
[void]$md.AppendLine('bytes never counts here; a raw copy stays a separate column (`raw_export`). A rendered PNG of a')
[void]$md.AppendLine('table or a preview screenshot is not a converted export')
[void]$md.AppendLine('for a table or model row. A family with an exporter in code but no per-row full run is `not_run`.')
[void]$md.AppendLine('')
[void]$md.AppendLine('Ledger column: `' + $ColumnName + '` (values `yes`, `no`, `not_run`, `not_applicable`), added')
[void]$md.AppendLine('after `converted_export`. The earlier `converted_export` column is kept unchanged as the recorded')
[void]$md.AppendLine('per-row manifest evidence; it is not the common-file-format definition.')
[void]$md.AppendLine('')
[void]$md.AppendLine('## Total')
[void]$md.AppendLine('')
[void]$md.AppendLine('| Status | Rows / 104,031 |')
[void]$md.AppendLine('| --- | ---: |')
[void]$md.AppendLine('| yes | ' + $totYes + ' |')
[void]$md.AppendLine('| no | ' + $totNo + ' |')
[void]$md.AppendLine('| not_run | ' + $totNotRun + ' |')
[void]$md.AppendLine('| not_applicable | ' + $totNotApplicable + ' |')
[void]$md.AppendLine('| sum | ' + ($totYes + $totNo + $totNotRun + $totNotApplicable) + ' |')
[void]$md.AppendLine('')
[void]$md.AppendLine('## Per family')
[void]$md.AppendLine('')
[void]$md.AppendLine('| Family | Rows | Preview yes | Target format | Converted export exists today | yes | no | not_run | not_applicable | Note |')
[void]$md.AppendLine('| --- | ---: | ---: | --- | --- | ---: | ---: | ---: | ---: | --- |')
foreach ($f in $famOrder) {
    $st = $famStats[$f]
    $t = $Targets[$f]
    [void]$md.AppendLine('| ' + $f + ' | ' + $st.Rows + ' | ' + $st.PreviewYes + ' | ' + $t.Target + ' | ' + $t.Today + ' | ' + $st.Yes + ' | ' + $st.No + ' | ' + $st.NotRun + ' | ' + $st.NotApplicable + ' | ' + $t.Note + ' |')
}
[void]$md.AppendLine('')
[void]$md.AppendLine('## Package rows')
[void]$md.AppendLine('')
$pkg = $famStats['package']
[void]$md.AppendLine('- Package ledger rows: **' + $pkg.Rows + '** (non-gap ' + $pkg.NonGap + ').')
[void]$md.AppendLine('- Package rows that passed preview: **' + $pkg.PreviewYes + '**.')
[void]$md.AppendLine('- Package rows with a converted export in a common file format: **' + $pkg.Yes + ' of ' + $pkg.Rows + '** total rows (**' + $pkg.Yes + ' pass; ' + $pkg.No + ' zero-member GPC2 rows refused by name; ' + $pkg.PreviewNoExport + ' preview-passing rows without a converted export**).')
[void]$md.AppendLine('- Format: a stored ZIP archive of each package member file plus `manifest.json` (UTF-8 member names, compression method 0), written by `DqixPackageZip`. GPC2 and LZ10 members are stored decoded with the bytes the existing readers already verified; stored members are kept as stored. The original package copy and raw member exports stay unchanged in separate columns and buttons.')
[void]$md.AppendLine('- Real-ROM proof: `tests/coverage/Invoke-DqixPackageCommonFormatProof.ps1` exported every package row from the accepted workspace; every produced ZIP was reopened with `System.IO.Compression.ZipFile` (manifest, entry names, member bytes and SHA-256) and tested with 7-Zip. The two zero-member GPC2 rows `fat:6638` and `fat:7487` are named refusals with inventory offset, format id GPC2 and 16 header bytes in `docs/workbench/export-package-common-format-manifest-2026-12-23.tsv`.')
[void]$md.AppendLine('')
[void]$md.AppendLine('## Families with no converted export yet')
[void]$md.AppendLine('')
$noFamilies = @()
foreach ($f in $famOrder) {
    $st = $famStats[$f]
    if ($st.Yes -eq 0 -and $f -ne 'unreferenced') { $noFamilies += $f }
}
[void]$md.AppendLine((($noFamilies | ForEach-Object { '`' + $_ + '`' }) -join ', ') + '.')
[void]$md.AppendLine('')
[void]$md.AppendLine('`map` (' + $famStats['map'].Rows + ' rows: ' + $famStats['map'].Yes + ' yes, ' + $famStats['map'].No + ' named refusals) and `font` (' + $famStats['font'].Rows + ' rows: ' + $famStats['font'].Yes + ' yes, ' + $famStats['font'].No + ' named refusal) are measured per row by the coverage-completion proof; no `not_run` row remains. `unreferenced` gap rows have no file (`not_applicable`, ' + $famStats['unreferenced'].Rows + ' rows).')
[void]$md.AppendLine('')
[void]$md.AppendLine('## Evidence')
[void]$md.AppendLine('')
[void]$md.AppendLine('- `docs/workbench/coverage-ledger.csv`: new column `' + $ColumnName + '`.')
[void]$md.AppendLine('- `docs/workbench/export-data-table-manifest-2026-12-16.tsv`: 224 data-table CSV/JSON passes; `docs/workbench/export-typed-numeric-full-manifest-2026-12-16.tsv`: 19 typed CSV passes; `docs/workbench/export-data-table-common-format-manifest-2026-12-23.tsv`: 60 open rows, 46 parsed NAT CSV/JSON passes and 14 named refusals with exact ROM reasons; `docs/workbench/export-data-table-common-format-proof-2026-12-23.tsv`: proof summary, opened in Microsoft Excel 16.0 and checked with Python 3.11 csv/json.')
[void]$md.AppendLine('- `docs/workbench/export-texture-member-common-format-manifest-2026-12-23.tsv`: 5,609 texture-member rows (4,820 pass: 1,168 PNG image members and 3,652 BCFG clip-list CSV, 120 also table PNG; 789 named refusals: 224 NCGR no grid, 126 BCFG header variants, 291 BNSC pairing, 148 BNCG palette); `docs/workbench/export-texture-member-common-format-proof-2026-12-23.tsv`: proof summary from the real-ROM probe.')
[void]$md.AppendLine('- Data-table proof script: `tests/coverage/Invoke-DqixDataTableCommonFormatProof.ps1` with independent verifier `tests/coverage/Verify-DqixDataTableCommonFormatOutputs.py`.')
[void]$md.AppendLine('- `docs/workbench/export-coverage-completion-manifest-2026-12-23.tsv`: 5,796 rows for battle-action, collision, event-script, script, unknown, map and font (5,185 pass; 611 named refusals with inventory offset, header bytes, format id and refusal_group); `docs/workbench/export-coverage-completion-proof-2026-12-23.tsv`: proof summary from `tests/coverage/Invoke-DqixCoverageCompletionProof.ps1` with independent Python verifier `tests/coverage/Verify-DqixCoverageCompletionOutputs.py` and a Blender glTF sample.')
[void]$md.AppendLine('- `docs/workbench/export-sound-common-format-manifest-2026-12-23.tsv`: 107 effect-table BEFF rows pass CSV/JSON/raw checks and 3 sound-defines #def rows pass; `sound_data.sadl` is refused (`refused: no #def header.`) and keeps a raw export.')
[void]$md.AppendLine('- `docs/workbench/export-sound-common-format-audio-proof-2026-12-23.tsv`: 1,964 MIDI sequence files (plus the browser-row anchor) opened with Python `mido`, and 2,104 WAV parts checked with Python `wave` (PCM 16-bit, channels, rate, frames, duration).')
[void]$md.AppendLine('- `docs/workbench/export-package-common-format-manifest-2026-12-23.tsv`: 8,193 package rows (8,191 pass, 2 zero-member GPC2 refusals). Pass rows carry ZIP SHA-256, ZIP bytes, member count, member bytes, manifest JSON check, `System.IO.Compression.ZipFile` check, 7-Zip test and inventory child hash check; refusal rows carry offset, header bytes, format id and reason.')
[void]$md.AppendLine('- Package proof script: `tests/coverage/Invoke-DqixPackageCommonFormatProof.ps1`; synthetic suite: `scripts/Test-DqixPackageExport.ps1` (361 assertions).')
[void]$md.AppendLine('- Sound proof script: `tests/coverage/Invoke-DqixSoundCommonFormatProof.ps1` with independent verifier `tests/coverage/Verify-DqixSoundCommonFormatOutputs.py`.')
[void]$md.AppendLine('- App export code checked: `DqixTextActions.Export` (TXT/JSON/CSV), `DqixTextureExport.Export` (PNG), `DqixGltfExport`/`DqixNsbmdExport` (glTF/GLB/OBJ), `DqixMovieTools.ExportMp4` (MP4), `DqixMidiExport`/`DqixAudioBrowser` (MIDI/WAV), `DqixAnimationFrameExport`/`DqixModelClipActions` (PNG/JSON), `DqixViewerExports.ExportMinimap`/`ExportCellFrame` (PNG), `DqixMapGeometryExport` (glTF/OBJ, 657 of 667 map rows proved), `DqixFontLibrary` (glyph PNG), `DqixMesFont` (MES PNG sheet, 24 of 25 rows proved), `DqixBattleActionPreviewPanel` (CSV/JSON), `DqixCollision.ExportObjTo` (OBJ), `DqixEventScriptPreviewPanel` and `DqixScriptPreviewPanel` (JSON/TXT), `DqixScriptDatPreviewPanel` and `DqixLooseBinPreviewPanel` (CSV/JSON), `DqixGameFont.ExportSheet` (PNG sheet folder).')
[void]$md.AppendLine('- `DqixPreviewExport` PNG table bitmaps exist for table families, but they are preview stills, not CSV/JSON/TXT conversions, so they do not count as converted export.')
[IO.File]::WriteAllText($MeasurementMarkdownPath, $md.ToString(), (New-Object System.Text.UTF8Encoding($false)))

if ($UpdateSummary) {
    if (!(Test-Path -LiteralPath $SummaryJsonPath -PathType Leaf)) { throw ('missing summary JSON: ' + $SummaryJsonPath) }
    if (!(Test-Path -LiteralPath $SummaryMarkdownPath -PathType Leaf)) { throw ('missing summary Markdown: ' + $SummaryMarkdownPath) }
    $ledgerBytes = (Get-Item -LiteralPath $LedgerPath).Length
    $sha = [Security.Cryptography.SHA256]::Create(); $stream = [IO.File]::OpenRead($LedgerPath)
    try { $ledgerSha = ([BitConverter]::ToString($sha.ComputeHash($stream))).Replace('-', '').ToLowerInvariant() } finally { $stream.Dispose(); $sha.Dispose() }
    $eval = [System.Text.RegularExpressions.MatchEvaluator]{ param($m) $m.Result('${1}') }

    $json = [IO.File]::ReadAllText($SummaryJsonPath)
    $re = New-Object System.Text.RegularExpressions.Regex('("Path":\s*"docs/workbench/coverage-ledger\.csv",[\s\S]*?"Bytes":\s*)\d+(,\s*"SHA256":\s*")[0-9a-f]{64}(")')
    $json = $re.Replace($json, [System.Text.RegularExpressions.MatchEvaluator]{ param($m) $m.Groups[1].Value + [string]$ledgerBytes + $m.Groups[2].Value + $ledgerSha + $m.Groups[3].Value })
    $re = New-Object System.Text.RegularExpressions.Regex('("CountsAllRows":\s*\{)\s*"yes":\s*\d+,\s*"no":\s*\d+,\s*"not_run":\s*\d+,\s*"not_applicable":\s*\d+,\s*"sum":\s*\d+\s*\}')
    $allText = $totYes.ToString() + ', "no":  ' + $totNo + ', "not_run":  ' + $totNotRun + ', "not_applicable":  ' + $totNotApplicable + ', "sum":  104031}'
    $json = $re.Replace($json, [System.Text.RegularExpressions.MatchEvaluator]{ param($m) $m.Groups[1].Value + '"yes":  ' + $allText })
    $re = New-Object System.Text.RegularExpressions.Regex('("CountsNonGapRows":\s*\{)\s*"yes":\s*\d+,\s*"no":\s*\d+,\s*"not_run":\s*\d+,\s*"not_applicable":\s*\d+,\s*"sum":\s*\d+\s*\}')
    $nonGapSum = $totYes + $totNo + $totNotRun + $totNaNg
    $nonGapText = $totYes.ToString() + ', "no":  ' + $totNo + ', "not_run":  ' + $totNotRun + ', "not_applicable":  ' + $totNaNg + ', "sum":  ' + $nonGapSum + '}'
    $json = $re.Replace($json, [System.Text.RegularExpressions.MatchEvaluator]{ param($m) $m.Groups[1].Value + '"yes":  ' + $nonGapText })
    $pkgSt = $famStats['package']
    $re = New-Object System.Text.RegularExpressions.Regex('("Package":\s*\{\s*"Rows":\s*)\d+(,\s*"PreviewYes":\s*)\d+(,\s*"ConvertedExportYes":\s*)\d+(,\s*"PreviewPassingWithoutConvertedExport":\s*)\d+')
    $json = $re.Replace($json, [System.Text.RegularExpressions.MatchEvaluator]{ param($m) $m.Groups[1].Value + $pkgSt.Rows + $m.Groups[2].Value + $pkgSt.PreviewYes + $m.Groups[3].Value + $pkgSt.Yes + $m.Groups[4].Value + $pkgSt.PreviewNoExport })
    foreach ($f in $famOrder) {
        $st = $famStats[$f]
        $pattern = '("' + [regex]::Escape($f) + '":\s*\{\s*"Rows":\s*)\d+(,\s*"PreviewYes":\s*)\d+(,\s*"Yes":\s*)\d+(,\s*"No":\s*)\d+(,\s*"NotRun":\s*)\d+(,\s*"NotApplicable":\s*)\d+'
        $re = New-Object System.Text.RegularExpressions.Regex($pattern)
        $vals = @($st.Rows, $st.PreviewYes, $st.Yes, $st.No, $st.NotRun, $st.NotApplicable)
        $repl = '${1}' + $vals[0] + '${2}' + $vals[1] + '${3}' + $vals[2] + '${4}' + $vals[3] + '${5}' + $vals[4] + '${6}' + $vals[5]
        $json = $re.Replace($json, $repl)
    }
    [IO.File]::WriteAllText($SummaryJsonPath, $json, (New-Object System.Text.UTF8Encoding($false)))

    $summary = [IO.File]::ReadAllText($SummaryMarkdownPath)
    $re = New-Object System.Text.RegularExpressions.Regex('(\| `docs/workbench/coverage-ledger\.csv` \|.*?; )\d+( bytes; SHA-256 `)[0-9a-f]{64}(`)')
    $summary = $re.Replace($summary, [System.Text.RegularExpressions.MatchEvaluator]{ param($m) $m.Groups[1].Value + [string]$ledgerBytes + $m.Groups[2].Value + $ledgerSha + $m.Groups[3].Value })
    $re = New-Object System.Text.RegularExpressions.Regex('(\| yes \| )\d+( \|\r?\n\| no \| )\d+( \|\r?\n\| not_run \| )\d+( \|\r?\n\| not_applicable \| )\d+( \|\r?\n\| sum \| )\d+( \|)')
    $summary = $re.Replace($summary, ('${1}' + $totYes + '${2}' + $totNo + '${3}' + $totNotRun + '${4}' + $totNotApplicable + '${5}' + ($totYes + $totNo + $totNotRun + $totNotApplicable) + '${6}'))
    $marker = '## Converted export in a common file format (Jay definition, 2026-12-23)'
    $mpos = $summary.IndexOf($marker)
    if ($mpos -lt 0) { throw 'summary Markdown lacks the converted-export section marker' }
    $head = $summary.Substring(0, $mpos)
    $tail = $summary.Substring($mpos)
    foreach ($f in $famOrder) {
        $st = $famStats[$f]
        $t = $Targets[$f]
        $re = New-Object System.Text.RegularExpressions.Regex('(?m)^\| ' + [regex]::Escape($f) + ' \|(?:[^|\r\n]*\|){8}\r?$')
        $line = '| ' + $f + ' | ' + $st.Rows + ' | ' + $st.PreviewYes + ' | ' + $t.Target + ' | ' + $t.Today + ' | ' + $st.Yes + ' | ' + $st.No + ' | ' + $st.NotRun + ' | ' + $st.NotApplicable + ' |'
        $tail = $re.Replace($tail, [System.Text.RegularExpressions.MatchEvaluator]{ param($m) $line })
    }
    $headLines = New-Object 'System.Collections.Generic.List[string]'
    foreach ($ln in [regex]::Split($head, "\r?\n")) {
        $m = [regex]::Match($ln, '^\| ([a-z-]+) \|')
        if ($m.Success -and $famStats.ContainsKey($m.Groups[1].Value)) {
            $parts = $ln.Split('|')
            if ($parts.Length -eq 15) {
                $parts[13] = ' ' + $famStats[$m.Groups[1].Value].Yes + ' '
                $ln = ($parts -join '|')
            }
        }
        $headLines.Add($ln)
    }
    $summary = ($headLines -join "`r`n") + $tail
    $pkgLine = '- Package rows: **' + $pkgSt.Rows + '** ledger rows, **' + $pkgSt.PreviewYes + '** passed preview. Package rows with a converted export in a common file format: **' + $pkgSt.Yes + ' of ' + $pkgSt.Rows + '** total rows (**' + $pkgSt.Yes + ' pass; ' + $pkgSt.No + ' zero-member GPC2 rows refused by name; ' + $pkgSt.PreviewNoExport + ' preview-passing rows without a converted export**). Package ZIP export writes member files plus manifest.json; raw package copy stays separate.'
    $re = New-Object System.Text.RegularExpressions.Regex('(?m)^- Package rows:[^\r\n]*')
    $summary = $re.Replace($summary, [System.Text.RegularExpressions.MatchEvaluator]{ param($m) $pkgLine })
    $noFam = @(); foreach ($f in $famOrder) { $st = $famStats[$f]; if ($st.Yes -eq 0 -and $f -ne 'unreferenced' -and $f -ne 'font' -and $f -ne 'map') { $noFam += $f } }
    $noLine = '- Families with no converted export yet: ' + (($noFam | ForEach-Object { '`' + $_ + '`' }) -join ', ') + '. `map` (glTF/OBJ exporter in code) and `font` (glyph PNG export, not row-mapped) are `not_run` per row; `unreferenced` gaps are `not_applicable`.'
    $re = New-Object System.Text.RegularExpressions.Regex('(?m)^- Families with no converted export yet:[^\r\n]*')
    $summary = $re.Replace($summary, [System.Text.RegularExpressions.MatchEvaluator]{ param($m) $noLine })
    [IO.File]::WriteAllText($SummaryMarkdownPath, $summary, (New-Object System.Text.UTF8Encoding($false)))
    $mdBytes = (Get-Item -LiteralPath $SummaryMarkdownPath).Length
    $mdSha = [Security.Cryptography.SHA256]::Create(); $mdStream = [IO.File]::OpenRead($SummaryMarkdownPath)
    try { $mdHash = ([BitConverter]::ToString($mdSha.ComputeHash($mdStream))).Replace('-', '').ToLowerInvariant() } finally { $mdStream.Dispose(); $mdSha.Dispose() }
    $re = New-Object System.Text.RegularExpressions.Regex('("SummaryMarkdown":\s*\{[\s\S]*?"Bytes":\s*)\d+(,\s*"SHA256":\s*")[0-9a-f]{64}(")')
    $json = $re.Replace($json, [System.Text.RegularExpressions.MatchEvaluator]{ param($m) $m.Groups[1].Value + [string]$mdBytes + $m.Groups[2].Value + $mdHash + $m.Groups[3].Value })
    [IO.File]::WriteAllText($SummaryJsonPath, $json, (New-Object System.Text.UTF8Encoding($false)))
    Write-Host ('updated summary counts and ledger hash: ' + $SummaryJsonPath + ' ; ' + $SummaryMarkdownPath)
}

Write-Host ('converted-export measurement: yes=' + $totYes + ' no=' + $totNo + ' not_run=' + $totNotRun + ' not_applicable=' + $totNotApplicable + ' package_yes=' + $famStats['package'].Yes + ' package_preview_yes=' + $famStats['package'].PreviewYes)
if ($RewriteLedger) { Write-Host ('rewrote ledger with column ' + $ColumnName + ': ' + $LedgerPath) }
