<# .SYNOPSIS
Checks that every coverage capability reported as pass or yes has its required evidence.

.DESCRIPTION
Reads the canonical coverage ledger, the preview manifests, the map scene export
summary and the equipment/item relationship manifest. It fails (non-zero exit)
when a capability is reported as pass without its evidence, for example:
  - preview=yes without a matching pass row in the preview manifest;
  - proof state that does not match the manifest preview kind or scope;
  - material/texture rendering pass without a material binding manifest;
  - animation playback pass without a playback manifest;
  - GUI verification pass without a production GUI manifest;
  - raw export pass without hash match;
  - common-format export pass without an export evidence token;
  - a preview pass whose PNG pixels decode as blank (all transparent or one flat
    colour), when a PNG path map is supplied with -PngEvidenceCsv.

It also prints before/after preview states from real data, including the
classification of the 9,347 preview=no rows, and can write a JSON report.

Agent 1 owns this file. It does not edit the ledger builder or the preview probe.
#>
[CmdletBinding()]
param(
    [string]$RepoRoot = '',
    [string]$LedgerPath = '',
    [string]$SummaryPath = '',
    [string]$ScopedManifestPath = '',
    [string]$PreviewManifestPath = '',
    [string]$PreviousCompletionPath = '',
    [string]$RelationshipManifestPath = '',
    [string]$MapSceneSummaryPath = '',
    [string]$PngEvidenceCsv = '',
    [string]$ReportPath = '',
    [switch]$SkipSummary,
    [switch]$SyntheticSubset
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($RepoRoot)) { $RepoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot) }
$RepoRoot = (Resolve-Path -LiteralPath $RepoRoot).Path
$Workbench = Join-Path $RepoRoot 'docs\workbench'
if ([string]::IsNullOrWhiteSpace($LedgerPath)) { $LedgerPath = Join-Path $Workbench 'coverage-ledger.csv' }
if ([string]::IsNullOrWhiteSpace($SummaryPath)) { $SummaryPath = Join-Path $Workbench 'coverage-ledger-summary.json' }
if ([string]::IsNullOrWhiteSpace($ScopedManifestPath)) { $ScopedManifestPath = Join-Path $Workbench 'manifests\preview-completion-scoped-2026-12-26.csv' }
if ([string]::IsNullOrWhiteSpace($PreviewManifestPath)) { $PreviewManifestPath = Join-Path $Workbench 'manifests\agent2-preview-manifest.csv' }
if ([string]::IsNullOrWhiteSpace($PreviousCompletionPath)) { $PreviousCompletionPath = Join-Path $Workbench 'manifests\agent2-preview-completion-2026-12-25.csv' }
if ([string]::IsNullOrWhiteSpace($RelationshipManifestPath)) { $RelationshipManifestPath = Join-Path $Workbench 'agent1-equipment-item-relationship-manifest-2026-12-26.json' }
if ([string]::IsNullOrWhiteSpace($MapSceneSummaryPath)) { $MapSceneSummaryPath = Join-Path $Workbench 'map-scene-export-batch-2026-12-18\map-scene-export-summary.json' }

foreach ($p in @($LedgerPath, $ScopedManifestPath, $PreviewManifestPath, $PreviousCompletionPath, $RelationshipManifestPath, $MapSceneSummaryPath)) {
    if (!(Test-Path -LiteralPath $p -PathType Leaf)) { throw ('Required input is missing: ' + $p) }
}

Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

public sealed class DqixCapabilityAuditResult
{
    public int Rows, NonGap, Gap;
    public int DiscoveryYes, RawYes, RawNo, RawNotMeasured, HashYes;
    public int StructuralPass, StructuralPartial, StructuralNotRun;
    public int GeometryYes, GeometryNo, GeometryNotMeasured, GeometryNA;
    public int TexturedYes, MaterialNo, MaterialNotVerified, MaterialNA;
    public int AnimationNo, AnimationNotVerified, AnimationNA;
    public int CommonYes, CommonNo, CommonNotRun, CommonNA;
    public int GuiYes, GuiNotVerified, GuiNA;
    public int PreviewYes, PreviewNo, PreviewNoNonGap, PreviewNoGap;
    public int ReaderYes, ReaderPartial, ReaderNo, ReaderNotMeasured, ReaderNA;
    public int FlatShadedYes;
    public int GapNotApplicable, AssembledArea;
    public int EmptyGeometry, EmptyZeroTriangles, EmptyNoVisiblePixels;
    public int BlankPng, OtherNamedRefusal, Unclassified;
    public int ReaderOnlyPass, PartialReaderPass, PartialVisiblePass, RenderedVisiblePass, RenderedBitmapPass, TexturedRenderingVerified;
    public int SeenPassRids, ConvertedYes, ConvertedNo;
    public int PngChecked, PngBlank, PngRendered;
    public int CanonicalPassCount, ScopedPassCount, TotalManifestPass, PreviousUnscopedCount;
    public int MapRowCount, DistinctMapAreas;
    public List<string> Violations = new List<string>();
    public List<string> RevokedIds = new List<string>();
    public List<string> BlankIds = new List<string>();
}

public static class DqixCapabilityAudit
{
    static readonly string[] ProofColumns = { "proof_reader_evidence", "proof_visible_geometry", "proof_material_binding", "proof_animation_playback", "proof_gui_opening" };
    static readonly Dictionary<string, string[]> ProofAllowed = BuildAllowed();
    static readonly string[] ReaderKinds = { "text-table-parsed","tdata-table-parsed","nat-string-bank","nat-table","beff-table","li5-table","battle-action-panel-table","event-script-panel-table","script-panel-table","script-dat-table","sound-defines-table","loose-bin-table","package-member-list","package-container-listing","gpc-package-member-list","bats-script-table","mes-font-metrics" };
    static readonly string[] PartialReaderKinds = { "bcfg-clip-name-table-partial" };
    static readonly string[] GeometryKinds = { "native-nsbmd-geometry-render","sprite-render","collision-view-render","minimap-obg-render","nitro-cell-view-render","animation-frame-preview-render","nitro-cell-animation-render" };
    static readonly string[] FlatKinds = { "native-nsbmd-geometry-render","native-nsbmd-geometry-visible-flat-render" };
    static readonly string[] AnimationFrameKinds = { "animation-frame-preview-render","nitro-cell-animation-render" };
    static readonly string[] RequiredColumns = {
        "resource_id","content_sha256","original_path","family","non_gap","discovery",
        "raw_export","raw_export_hash_match","hash_verification","preview","converted_export",
        "converted_export_common_format","gui_verification","failure","failure_reason",
        "evidence_refs","not_applicable_reason","proof_reader_evidence","proof_visible_geometry",
        "proof_material_binding","proof_animation_playback","proof_gui_opening"
    };

    static Dictionary<string, string[]> BuildAllowed()
    {
        Dictionary<string, string[]> d = new Dictionary<string, string[]>();
        d["proof_reader_evidence"] = new string[] { "yes","partial","no","not_measured","not_applicable" };
        d["proof_visible_geometry"] = new string[] { "yes","no","not_measured","not_applicable" };
        d["proof_material_binding"] = new string[] { "yes","partial","no","not_verified","not_measured","not_applicable" };
        d["proof_animation_playback"] = new string[] { "yes","partial","no","not_verified","not_measured","not_applicable" };
        d["proof_gui_opening"] = new string[] { "yes","no","not_verified","not_measured","not_applicable" };
        return d;
    }

    static bool Contains(string[] arr, string value)
    {
        for (int i = 0; i < arr.Length; i++) if (arr[i] == value) return true;
        return false;
    }

    static string[] ExpectedProof(string kind, string scope)
    {
        if (scope == "visible_geometry") return new string[] { "no","yes","no","no","not_verified" };
        if (scope == "partial") return new string[] { "partial","yes","not_verified","not_verified","not_verified" };
        if (Contains(PartialReaderKinds, kind)) return new string[] { "partial","no","not_verified","not_verified","not_verified" };
        if (Contains(ReaderKinds, kind)) return new string[] { "yes","no","not_verified","not_verified","not_verified" };
        if (Contains(FlatKinds, kind)) return new string[] { "no","yes","no","not_verified","not_verified" };
        if (Contains(GeometryKinds, kind)) return new string[] { "no","yes","no", Contains(AnimationFrameKinds, kind) ? "no" : "not_verified", "not_verified" };
        return new string[] { "no","no","not_verified","not_verified","not_verified" };
    }

    public static string ClassifyPng(string path, out int width, out int height, out int total, out int distinct)
    {
        width = 0; height = 0; total = 0; distinct = 0;
        using (Bitmap bitmap = new Bitmap(path))
        {
            width = bitmap.Width; height = bitmap.Height; total = width * height;
            BitmapData data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int stride = data.Stride;
                byte[] buffer = new byte[stride * height];
                Marshal.Copy(data.Scan0, buffer, 0, buffer.Length);
                bool allTransparent = true;
                bool sameRgb = true;
                HashSet<int> colours = new HashSet<int>();
                int firstR = -1, firstG = -1, firstB = -1;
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
                        if (colours.Count < 1024) colours.Add((a << 24) | (r << 16) | (g << 8) | b);
                    }
                }
                distinct = colours.Count;
                if (total == 0) return "blank_empty_image";
                if (allTransparent) return "blank_transparent";
                if (sameRgb) return "blank_flat_colour";
                return "rendered";
            }
            finally { bitmap.UnlockBits(data); }
        }
    }

    static List<string[]> ReadCsv(string path)
    {
        List<string[]> rows = new List<string[]>();
        string text = File.ReadAllText(path, Encoding.UTF8);
        if (text.Length > 0 && text[0] == '\uFEFF') text = text.Substring(1);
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
            else
            {
                if (c == '"') quoted = true;
                else if (c == ',') { fields.Add(cell.ToString()); cell.Length = 0; }
                else if (c == '\n')
                {
                    fields.Add(cell.ToString().TrimEnd('\r')); cell.Length = 0;
                    rows.Add(fields.ToArray()); fields.Clear();
                }
                else cell.Append(c);
            }
        }
        if (cell.Length > 0 || fields.Count > 0) { fields.Add(cell.ToString().TrimEnd('\r')); rows.Add(fields.ToArray()); }
        return rows;
    }

    static Dictionary<string,int> Index(string[] header)
    {
        Dictionary<string,int> idx = new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < header.Length; i++) idx[header[i].Trim().ToLowerInvariant()] = i;
        return idx;
    }

    static string F(string[] row, Dictionary<string,int> idx, string name)
    {
        int i;
        if (!idx.TryGetValue(name, out i)) return "";
        if (i >= row.Length) return "";
        return (row[i] ?? "").Trim();
    }

    static void Add(List<string> list, string capability, string detail)
    {
        if (list.Count < 200) list.Add(capability + ": " + detail);
    }

    sealed class PassInfo { public string Sha, Kind, Scope, OutSha, OutCount, Source; }
    sealed class RefusedInfo { public string Reason, Kind, Scope, OutCount, OutSha; }

    public static DqixCapabilityAuditResult Run(string ledgerPath, string previewManifestPath, string scopedManifestPath, string previousCompletionPath, string pngEvidenceCsv, bool syntheticSubset)
    {
        DqixCapabilityAuditResult res = new DqixCapabilityAuditResult();
        Regex hex64 = new Regex("^[0-9a-fA-F]{64}$", RegexOptions.Compiled);

        Dictionary<string, PassInfo> passMap = new Dictionary<string, PassInfo>(StringComparer.Ordinal);
        HashSet<string> scopedPassSet = new HashSet<string>(StringComparer.Ordinal);
        Dictionary<string, RefusedInfo> scopedRefused = new Dictionary<string, RefusedInfo>(StringComparer.Ordinal);
        HashSet<string> previousPass = new HashSet<string>(StringComparer.Ordinal);
        Dictionary<string, string> previousKind = new Dictionary<string, string>(StringComparer.Ordinal);

        List<string[]> manifest = ReadCsv(previewManifestPath);
        Dictionary<string,int> mh = Index(manifest[0]);
        for (int i = 1; i < manifest.Count; i++)
        {
            string[] r = manifest[i];
            string rid = F(r, mh, "resource_id");
            if (rid.Length == 0) continue;
            if (F(r, mh, "status").ToLowerInvariant() != "pass") continue;
            if (passMap.ContainsKey(rid)) Add(res.Violations, "preview_manifest", "duplicate pass resource_id in canonical manifest: " + rid);
            PassInfo p = new PassInfo();
            p.Sha = F(r, mh, "content_sha256").ToLowerInvariant();
            p.Kind = F(r, mh, "preview_kind");
            p.Scope = F(r, mh, "scope").ToLowerInvariant();
            p.OutSha = F(r, mh, "output_sha256");
            p.OutCount = F(r, mh, "output_count");
            p.Source = "agent2-preview-manifest.csv";
            passMap[rid] = p;
        }
        res.CanonicalPassCount = passMap.Count;

        List<string[]> scoped = ReadCsv(scopedManifestPath);
        Dictionary<string,int> sh = Index(scoped[0]);
        for (int i = 1; i < scoped.Count; i++)
        {
            string[] r = scoped[i];
            string rid = F(r, sh, "resource_id");
            if (rid.Length == 0) continue;
            string st = F(r, sh, "status").ToLowerInvariant();
            string scope = F(r, sh, "scope").ToLowerInvariant();
            string kind = F(r, sh, "preview_kind");
            string outCount = F(r, sh, "output_count");
            string outSha = F(r, sh, "output_sha256");
            if (st == "pass")
            {
                if (scope == "none") Add(res.Violations, "preview_manifest", "scoped pass has scope none: " + rid);
                if (passMap.ContainsKey(rid)) Add(res.Violations, "preview_manifest", "scoped pass collides with canonical pass: " + rid);
                scopedPassSet.Add(rid);
                PassInfo p = new PassInfo();
                p.Sha = F(r, sh, "content_sha256").ToLowerInvariant();
                p.Kind = kind; p.Scope = scope; p.OutSha = outSha; p.OutCount = outCount;
                p.Source = "preview-completion-scoped-2026-12-26.csv";
                passMap[rid] = p;
            }
            else
            {
                RefusedInfo ri = new RefusedInfo();
                ri.Reason = F(r, sh, "reason"); ri.Kind = kind; ri.Scope = scope; ri.OutCount = outCount; ri.OutSha = outSha;
                scopedRefused[rid] = ri;
            }
        }
        res.ScopedPassCount = passMap.Count - res.CanonicalPassCount;
        res.TotalManifestPass = passMap.Count;

        List<string[]> prev = ReadCsv(previousCompletionPath);
        Dictionary<string,int> ph = Index(prev[0]);
        for (int i = 1; i < prev.Count; i++)
        {
            string[] r = prev[i];
            string rid = F(r, ph, "resource_id");
            if (rid.Length == 0) continue;
            if (F(r, ph, "status").ToLowerInvariant() == "pass")
            {
                previousPass.Add(rid);
                previousKind[rid] = F(r, ph, "preview_kind");
            }
        }
        res.PreviousUnscopedCount = previousPass.Count;
        foreach (string rid in previousPass)
        {
            string kind;
            if (previousKind.TryGetValue(rid, out kind) && kind == "native-nsbmd-geometry-render" && scopedRefused.ContainsKey(rid))
            {
                res.RevokedIds.Add(rid);
            }
        }

        Dictionary<string,string> pngMap = new Dictionary<string,string>(StringComparer.Ordinal);
        if (!String.IsNullOrWhiteSpace(pngEvidenceCsv))
        {
            List<string[]> pngRows = ReadCsv(pngEvidenceCsv);
            Dictionary<string,int> pngH = Index(pngRows[0]);
            if (!pngH.ContainsKey("resource_id") || !pngH.ContainsKey("png_path")) throw new Exception("PngEvidenceCsv needs resource_id and png_path columns");
            for (int i = 1; i < pngRows.Count; i++)
            {
                string rid = F(pngRows[i], pngH, "resource_id");
                string path = F(pngRows[i], pngH, "png_path");
                if (rid.Length > 0 && path.Length > 0) pngMap[rid] = path;
            }
        }

        List<string[]> ledger = ReadCsv(ledgerPath);
        if (ledger.Count < 2) throw new Exception("Ledger has no rows");
        Dictionary<string,int> lh = Index(ledger[0]);
        foreach (string c in RequiredColumns) if (!lh.ContainsKey(c)) throw new Exception("Ledger is missing required column: " + c);
        res.Rows = ledger.Count - 1;
        HashSet<string> seenPass = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> mapAreas = new HashSet<string>(StringComparer.Ordinal);

        for (int i = 1; i < ledger.Count; i++)
        {
            string[] r = ledger[i];
            string rid = F(r, lh, "resource_id");
            string sha = F(r, lh, "content_sha256").ToLowerInvariant();
            string path = F(r, lh, "original_path");
            string family = F(r, lh, "family");
            bool ng = F(r, lh, "non_gap") == "1";
            if (ng) res.NonGap++; else res.Gap++;
            if (family == "map" && ng)
            {
                res.MapRowCount++;
                string area = path;
                int bang = area.IndexOf('!');
                if (bang >= 0) area = area.Substring(0, bang);
                area = area.Replace("data/data/map/", "");
                if (area.EndsWith(".ambl", StringComparison.OrdinalIgnoreCase)) area = area.Substring(0, area.Length - 5);
                else if (area.EndsWith(".amdj", StringComparison.OrdinalIgnoreCase)) area = area.Substring(0, area.Length - 5);
                if (area.Length > 0) mapAreas.Add(area);
            }

            string discovery = F(r, lh, "discovery");
            string raw = F(r, lh, "raw_export");
            string rawMatch = F(r, lh, "raw_export_hash_match");
            string hash = F(r, lh, "hash_verification");
            string preview = F(r, lh, "preview");
            string converted = F(r, lh, "converted_export");
            string common = F(r, lh, "converted_export_common_format");
            string gui = F(r, lh, "gui_verification");
            string refs = F(r, lh, "evidence_refs");
            string pr = F(r, lh, "proof_reader_evidence");
            string pg = F(r, lh, "proof_visible_geometry");
            string pm = F(r, lh, "proof_material_binding");
            string pa = F(r, lh, "proof_animation_playback");
            string pgu = F(r, lh, "proof_gui_opening");

            if (Contains(ProofAllowed["proof_reader_evidence"], pr) == false) Add(res.Violations, "proof_state", "proof_reader_evidence has unknown value \"" + pr + "\" on " + rid);
            if (Contains(ProofAllowed["proof_visible_geometry"], pg) == false) Add(res.Violations, "proof_state", "proof_visible_geometry has unknown value \"" + pg + "\" on " + rid);
            if (Contains(ProofAllowed["proof_material_binding"], pm) == false) Add(res.Violations, "proof_state", "proof_material_binding has unknown value \"" + pm + "\" on " + rid);
            if (Contains(ProofAllowed["proof_animation_playback"], pa) == false) Add(res.Violations, "proof_state", "proof_animation_playback has unknown value \"" + pa + "\" on " + rid);
            if (Contains(ProofAllowed["proof_gui_opening"], pgu) == false) Add(res.Violations, "proof_state", "proof_gui_opening has unknown value \"" + pgu + "\" on " + rid);

            if (discovery == "yes")
            {
                if (rid.Length == 0 || !hex64.IsMatch(sha) || path.Length == 0) Add(res.Violations, "resource_discovery", "yes without resource_id/content_sha256/original_path on " + rid);
                else res.DiscoveryYes++;
            }
            if (raw == "yes")
            {
                res.RawYes++;
                if (rawMatch != "yes" || hash != "yes") Add(res.Violations, "raw_extraction", "raw_export=yes without raw_export_hash_match=yes and hash_verification=yes on " + rid);
            }
            else if (raw == "no") res.RawNo++; else res.RawNotMeasured++;
            if (hash == "yes")
            {
                if (raw != "yes" || rawMatch != "yes") Add(res.Violations, "independent_verification", "hash_verification=yes without raw_export=yes and hash match on " + rid);
                else res.HashYes++;
            }
            if (converted == "yes") res.ConvertedYes++; else if (converted == "no") res.ConvertedNo++;

            if (pr == "yes") res.ReaderYes++; else if (pr == "partial") res.ReaderPartial++; else if (pr == "no") res.ReaderNo++; else if (pr == "not_applicable") res.ReaderNA++; else res.ReaderNotMeasured++;
            if (pg == "yes") res.GeometryYes++; else if (pg == "no") res.GeometryNo++; else if (pg == "not_applicable") res.GeometryNA++; else res.GeometryNotMeasured++;
            if (pr == "yes" || pg == "yes") res.StructuralPass++; else if (pr == "partial") res.StructuralPartial++; else if (ng) res.StructuralNotRun++;

            if (pg == "yes" && preview != "yes") Add(res.Violations, "geometry_rendering", "visible geometry pass without preview=yes on " + rid);
            if (pm == "yes") { res.TexturedYes++; Add(res.Violations, "textured_rendering", "material binding pass has no verified material binding manifest on " + rid); }
            else if (pm == "no") res.MaterialNo++; else if (pm == "not_applicable") res.MaterialNA++; else res.MaterialNotVerified++;
            if (pa == "yes") Add(res.Violations, "animation_compatibility", "animation playback pass has no playback manifest on " + rid);
            else if (pa == "no") res.AnimationNo++; else if (pa == "not_applicable") res.AnimationNA++; else res.AnimationNotVerified++;
            if (pgu == "yes") Add(res.Violations, "production_gui_accessibility", "proof_gui_opening=yes without a production GUI manifest on " + rid);
            if (gui == "yes") { res.GuiYes++; Add(res.Violations, "production_gui_accessibility", "gui_verification=yes without a production GUI manifest on " + rid); }
            else if (gui == "not_applicable") res.GuiNA++; else res.GuiNotVerified++;

            if (common == "yes")
            {
                if (!refs.Contains("export-")) Add(res.Violations, "common_format_export", "converted_export_common_format=yes without export evidence token on " + rid);
                if (!ng) Add(res.Violations, "common_format_export", "common-format export yes on a gap row " + rid);
                res.CommonYes++;
            }
            else if (common == "no") res.CommonNo++; else if (common == "not_applicable") res.CommonNA++; else res.CommonNotRun++;

            if (preview == "yes")
            {
                res.PreviewYes++;
                PassInfo m;
                if (!passMap.TryGetValue(rid, out m))
                {
                    Add(res.Violations, "preview", "preview=yes has no pass row in the preview manifests on " + rid);
                }
                else
                {
                    seenPass.Add(rid);
                    if (m.Sha != sha) Add(res.Violations, "preview", "manifest content_sha256 does not equal ledger content_sha256 on " + rid);
                    if (m.Scope == "none") Add(res.Violations, "preview", "scope none counted as preview yes on " + rid);
                    if (m.OutSha.Length > 0 && !hex64.IsMatch(m.OutSha)) Add(res.Violations, "preview", "pass output_sha256 is not 64 hex on " + rid);
                    string[] exp = ExpectedProof(m.Kind, m.Scope);
                    string[] got = new string[] { pr, pg, pm, pa, pgu };
                    for (int k = 0; k < 5; k++)
                    {
                        if (got[k] != exp[k]) { Add(res.Violations, "proof_state", "proof " + ProofColumns[k] + " is " + got[k] + " but manifest kind " + m.Kind + " scope " + m.Scope + " expects " + exp[k] + " on " + rid); break; }
                    }
                    if (m.Scope == "visible_geometry" || Contains(FlatKinds, m.Kind))
                    {
                        res.FlatShadedYes++;
                        if (pm == "yes") Add(res.Violations, "textured_rendering", "flat-shaded geometry preview counted as textured rendering on " + rid);
                    }
                    bool isFlat = (m.Scope == "visible_geometry" || Contains(FlatKinds, m.Kind));
                    if (isFlat) { }
                    else if (Contains(PartialReaderKinds, m.Kind) && pg == "yes") res.PartialVisiblePass++;
                    else if (Contains(PartialReaderKinds, m.Kind)) res.PartialReaderPass++;
                    else if (Contains(ReaderKinds, m.Kind)) res.ReaderOnlyPass++;
                    else if (pg == "yes") res.RenderedVisiblePass++;
                    else res.RenderedBitmapPass++;
                    string pngPath;
                    if (pngMap.TryGetValue(rid, out pngPath))
                    {
                        res.PngChecked++;
                        if (!File.Exists(pngPath)) Add(res.Violations, "preview", "PNG evidence path is missing for " + rid + ": " + pngPath);
                        else
                        {
                            int w, h, t, d;
                            string pixelState = ClassifyPng(pngPath, out w, out h, out t, out d);
                            if (pixelState.StartsWith("blank_"))
                            {
                                res.PngBlank++;
                                res.BlankIds.Add(rid);
                                Add(res.Violations, "blank_png", "preview pass has blank PNG pixel state " + pixelState + " on " + rid);
                            }
                            else res.PngRendered++;
                        }
                    }
                }
            }
            else if (preview == "no")
            {
                res.PreviewNo++;
                if (ng)
                {
                    res.PreviewNoNonGap++;
                    if (scopedPassSet.Contains(rid)) Add(res.Violations, "preview", "scoped pass not counted as preview yes on " + rid);
                    RefusedInfo ri;
                    if (!scopedRefused.TryGetValue(rid, out ri))
                    {
                        res.Unclassified++;
                        Add(res.Violations, "preview_state", "preview=no non-gap row has no scoped refusal state on " + rid);
                    }
                    else
                    {
                        if (ri.OutCount != "0") Add(res.Violations, "preview", "refused row has non-zero output_count on " + rid);
                        if (ri.Reason.Contains("holds no triangles") || ri.Reason.Contains("rendered no visible pixels"))
                        {
                            res.EmptyGeometry++;
                            if (ri.Reason.Contains("holds no triangles")) res.EmptyZeroTriangles++; else res.EmptyNoVisiblePixels++;
                        }
                        else if (ri.Reason.Contains("map scene preview is rendered per assembled multi-row area"))
                        {
                            res.AssembledArea++;
                        }
                        else
                        {
                            if (ri.Reason.Length == 0) { res.Unclassified++; Add(res.Violations, "preview_state", "named refusal has empty reason on " + rid); }
                            else res.OtherNamedRefusal++;
                        }
                    }
                }
                else
                {
                    res.PreviewNoGap++;
                    res.GapNotApplicable++;
                    if (pr != "not_applicable") Add(res.Violations, "preview_state", "gap row proof state is not not_applicable on " + rid);
                }
            }
            else Add(res.Violations, "preview", "unknown preview value \"" + preview + "\" on " + rid);
        }

        res.SeenPassRids = seenPass.Count;
        if (!syntheticSubset)
        {
            if (seenPass.Count != res.TotalManifestPass) Add(res.Violations, "preview", "manifest pass rows " + res.TotalManifestPass + " do not equal ledger preview=yes rows matched " + seenPass.Count);
            foreach (string rid in passMap.Keys)
            {
                if (!seenPass.Contains(rid)) Add(res.Violations, "preview", "manifest pass row is not preview=yes in ledger: " + rid);
            }
        }
        if (pngMap.Count > 0) res.BlankPng = res.PngBlank;
        if (res.TexturedYes != 0) Add(res.Violations, "textured_rendering", "textured rendering reported yes " + res.TexturedYes + " times without a binding manifest");
        if (res.GuiYes != 0) Add(res.Violations, "production_gui_accessibility", "gui_verification yes " + res.GuiYes + " times without a GUI manifest");
        if (res.PreviewNoNonGap != (res.EmptyGeometry + res.AssembledArea + res.OtherNamedRefusal + res.BlankPng + res.Unclassified))
            Add(res.Violations, "preview_state", "preview=no non-gap buckets do not sum to preview=no non-gap rows");
        res.DistinctMapAreas = mapAreas.Count;
        return res;
    }
}
"@

$audit = [DqixCapabilityAudit]::Run($LedgerPath, $PreviewManifestPath, $ScopedManifestPath, $PreviousCompletionPath, $PngEvidenceCsv, $SyntheticSubset.IsPresent)
$violations = New-Object System.Collections.ArrayList
foreach ($v in $audit.Violations) { [void]$violations.Add($v) }
function Add-Violation([string]$Capability, [string]$Detail) {
    if ($violations.Count -lt 250) { [void]$violations.Add($Capability + ': ' + $Detail) }
}

# ---------------- relationship manifest check ----------------
$rel = Get-Content -LiteralPath $RelationshipManifestPath -Raw | ConvertFrom-Json
if ([string]$rel.Kind -ne 'dqix-equipment-item-relationship-manifest') { Add-Violation 'relationship_resolution' 'relationship manifest Kind is wrong' }
if ([string]$rel.Generator -notlike 'DqixSemanticIndexGenerator/*') { Add-Violation 'relationship_resolution' 'relationship manifest Generator is wrong' }
$eqDefs = [int]$rel.Coverage.Equipment.Definitions
$itDefs = [int]$rel.Coverage.Items.Definitions
if ($eqDefs -ne 944) { Add-Violation 'semantic_naming' ('equipment definitions ' + $eqDefs + ' do not equal 944') }
if ($itDefs -ne 1178) { Add-Violation 'semantic_naming' ('item definitions ' + $itDefs + ' do not equal 1178') }
foreach ($lang in @('de','en','es','fr','it')) {
    if ([int]$rel.Coverage.NamesPerLanguage.Equipment.$lang -ne $eqDefs) { Add-Violation 'semantic_naming' ('equipment verified names for ' + $lang + ' do not equal definitions') }
    if ([int]$rel.Coverage.NamesPerLanguage.Items.$lang -ne $itDefs) { Add-Violation 'semantic_naming' ('item verified names for ' + $lang + ' do not equal definitions') }
}
$verifiedNameEntries = ($eqDefs + $itDefs) * 5
$rcEq = $rel.RelationshipCounts.Equipment
$rcIt = $rel.RelationshipCounts.Items
$eqVerified = 0; $itVerified = 0; $eqInferred = 0; $itInferred = 0; $eqAmbiguous = 0; $itAmbiguous = 0
foreach ($p in $rcEq.PSObject.Properties) {
    $val = [int]$p.Value
    if ($p.Name -like '*:verified') { $eqVerified += $val }
    elseif ($p.Name -like '*:inferred') { $eqInferred += $val }
    elseif ($p.Name -like '*:ambiguous') { $eqAmbiguous += $val }
}
foreach ($p in $rcIt.PSObject.Properties) {
    $val = [int]$p.Value
    if ($p.Name -like '*:verified') { $itVerified += $val }
    elseif ($p.Name -like '*:inferred') { $itInferred += $val }
    elseif ($p.Name -like '*:ambiguous') { $itAmbiguous += $val }
}
if ($eqVerified -ne 960) { Add-Violation 'relationship_resolution' ('equipment verified edges ' + $eqVerified + ' do not equal 960') }
if ($itVerified -ne 2138) { Add-Violation 'relationship_resolution' ('item verified edges ' + $itVerified + ' do not equal 2138') }
if ($eqInferred -ne 3988) { Add-Violation 'relationship_resolution' ('equipment inferred edges ' + $eqInferred + ' do not equal 3988') }
if ($itInferred -ne 4220) { Add-Violation 'relationship_resolution' ('item inferred edges ' + $itInferred + ' do not equal 4220') }
if ($eqAmbiguous -ne 3 -or $itAmbiguous -ne 3) { Add-Violation 'relationship_resolution' 'ambiguous edges are not 3 for each set' }
if ([int]$rel.Unresolved.Summary.EquipmentEntitiesWithUnresolved -ne 244) { Add-Violation 'relationship_resolution' 'equipment unresolved entities are not 244' }
if ([int]$rel.Unresolved.Summary.ItemEntitiesWithUnresolved -ne 478) { Add-Violation 'relationship_resolution' 'item unresolved entities are not 478' }
if ([int]$rel.Unresolved.Summary.TextureParseFailures -ne 0) { Add-Violation 'relationship_resolution' 'texture parse failures are not 0' }

# ---------------- map scene assembled area check ----------------
$map = Get-Content -LiteralPath $MapSceneSummaryPath -Raw | ConvertFrom-Json
$mapAreasSurveyed = [int]$map.AreaCount
if ($mapAreasSurveyed -ne 669) { Add-Violation 'assembled_map' ('map areas surveyed ' + $mapAreasSurveyed + ' do not equal 669') }
$mapPass = [int]$map.StatusCounts.pass
$mapMissing = [int]$map.StatusCounts.'pass-missing'
$mapFail = [int]$map.StatusCounts.fail
if (($mapPass + $mapMissing) -ne 659) { Add-Violation 'assembled_map' 'map exported areas do not equal 659' }
if ($mapFail -ne 10) { Add-Violation 'assembled_map' 'map failed areas do not equal 10' }
if (!$SyntheticSubset) {
    if ($audit.AssembledArea -ne 667) { Add-Violation 'assembled_map' ('ledger map rows classified as assembled_area_unit ' + $audit.AssembledArea + ' do not equal 667') }
    if ($audit.DistinctMapAreas -ne 667) { Add-Violation 'assembled_map' ('distinct ledger map areas ' + $audit.DistinctMapAreas + ' do not equal 667') }
}

# ---------------- summary consistency ----------------
if (!$SkipSummary) {
    if (!(Test-Path -LiteralPath $SummaryPath -PathType Leaf)) { throw ('Summary is missing: ' + $SummaryPath) }
    $summary = Get-Content -LiteralPath $SummaryPath -Raw | ConvertFrom-Json
    $previewCap = $null
    foreach ($c in $summary.Capabilities) { if ([string]$c.Name -eq 'preview') { $previewCap = $c; break } }
    if ($null -eq $previewCap) { Add-Violation 'summary' 'summary has no preview capability' }
    else {
        if ([int]$previewCap.CountsNonGapRows.yes -ne $audit.PreviewYes) { Add-Violation 'summary' ('summary preview yes ' + $previewCap.CountsNonGapRows.yes + ' does not equal ledger ' + $audit.PreviewYes) }
        if ([int]$previewCap.CountsNonGapRows.no -ne $audit.PreviewNoNonGap) { Add-Violation 'summary' ('summary preview no non-gap ' + $previewCap.CountsNonGapRows.no + ' does not equal ledger ' + $audit.PreviewNoNonGap) }
    }
    $guiCap = $null
    foreach ($c in $summary.Capabilities) { if ([string]$c.Name -eq 'gui_verification') { $guiCap = $c; break } }
    if ($null -eq $guiCap -or [int]$guiCap.CountsNonGapRows.yes -ne 0 -or [int]$guiCap.CountsNonGapRows.not_verified -ne $audit.NonGap) { Add-Violation 'production_gui_accessibility' 'summary gui_verification is not all not_verified with 0 yes' }
    $pt = $summary.ProofTypes
    if ([int]$pt.CountsNonGapRows.material_binding.yes -ne 0) { Add-Violation 'textured_rendering' 'summary proof material_binding has yes without a binding manifest' }
    if ([int]$pt.CountsNonGapRows.animation_playback.yes -ne 0) { Add-Violation 'animation_compatibility' 'summary proof animation_playback has yes without a playback manifest' }
    if ([int]$pt.CountsNonGapRows.gui_opening.yes -ne 0) { Add-Violation 'production_gui_accessibility' 'summary proof gui_opening has yes without a GUI manifest' }
    if ([int]$pt.PreviewPassCounts.CurrentYesNonGapRows -ne $audit.PreviewYes) { Add-Violation 'summary' 'summary ProofTypes preview yes does not equal ledger preview yes' }
}

$verdict = if ($violations.Count -eq 0) { 'PASS' } else { 'FAIL' }

$report = [ordered]@{
    Kind = 'dqix-coverage-capability-audit'
    Date = '2026-12-26'
    Verdict = $verdict
    ViolationCount = $violations.Count
    Violations = @($violations)
    Ledger = [ordered]@{ Path = (Split-Path -Leaf $LedgerPath); Rows = $audit.Rows; NonGap = $audit.NonGap; Gap = $audit.Gap }
    Capabilities = [ordered]@{
        resource_discovery = [ordered]@{ Unit = 'occurrence'; Pass = $audit.DiscoveryYes; Status = 'measured from ledger discovery column' }
        raw_extraction = [ordered]@{ Unit = 'non-gap occurrence'; Pass = $audit.RawYes; Status = 'measured from raw_export + hash match' }
        structural_decoding = [ordered]@{ Unit = 'occurrence'; Pass = $audit.StructuralPass; Partial = $audit.StructuralPartial; NotRun = $audit.StructuralNotRun; ReaderYes = $audit.ReaderYes; GeometryYes = $audit.GeometryYes }
        geometry_rendering = [ordered]@{ Unit = 'occurrence'; Pass = $audit.GeometryYes; FlatShadedOnly = $audit.FlatShadedYes; Note = 'flat-shaded pass proves geometry only' }
        textured_rendering = [ordered]@{ Unit = 'occurrence'; Pass = $audit.TexturedYes; Status = 'not_run / not_verified; no material binding manifest' }
        animation_compatibility = [ordered]@{ Unit = 'animation clip or animated entity'; Pass = 0; Status = 'not_run / not_verified; no playback manifest' }
        common_format_export = [ordered]@{ Unit = 'non-gap occurrence'; Pass = $audit.CommonYes; No = $audit.CommonNo; NotRun = $audit.CommonNotRun; NotApplicable = $audit.CommonNA }
        export_fidelity = [ordered]@{ Unit = 'exported file'; Pass = 0; Status = 'not_run; no per-row fidelity manifest' }
        production_gui_accessibility = [ordered]@{ Unit = 'non-gap occurrence'; Pass = $audit.GuiYes; NotVerified = $audit.GuiNotVerified; NotApplicable = $audit.GuiNA }
        independent_verification = [ordered]@{ Unit = 'evidence claim'; Pass = $audit.HashYes; Note = 'raw-byte hash verification only; rendered/export/GUI independence not run' }
        semantic_naming = [ordered]@{ Unit = 'semantic entity'; EquipmentDefinitions = $eqDefs; ItemDefinitions = $itDefs; EquipmentItemVerifiedNameEntries = $verifiedNameEntries; TotalVerifiedNameEntriesIncludingMonsters = 12795; Status = 'equipment/item verified from committed relationship manifest; monster from workspace semantic-index doc' }
        resource_relationship_resolution = [ordered]@{ Unit = 'relationship edge'; EquipmentVerified = $eqVerified; ItemVerified = $itVerified; EquipmentInferred = $eqInferred; ItemInferred = $itInferred; EquipmentAmbiguous = $eqAmbiguous; ItemAmbiguous = $itAmbiguous }
    }
    PreviewStates = [ordered]@{
        PreviewYes = $audit.PreviewYes
        PreviewNo = $audit.PreviewNo
        PreviewNoNonGap = $audit.PreviewNoNonGap
        PreviewNoGap = $audit.PreviewNoGap
        PreviewNoClassification = [ordered]@{
            gap_not_applicable = $audit.GapNotApplicable
            assembled_area_unit = $audit.AssembledArea
            empty_geometry = $audit.EmptyGeometry
            empty_geometry_zero_triangles = $audit.EmptyZeroTriangles
            empty_geometry_no_visible_pixels = $audit.EmptyNoVisiblePixels
            blank_png = $audit.BlankPng
            flat_shaded_only = 0
            other_named_refusal = $audit.OtherNamedRefusal
            unclassified = $audit.Unclassified
        }
        PreviewYesStates = [ordered]@{
            geometry_only_flat_shaded = $audit.FlatShadedYes
            reader_only = $audit.ReaderOnlyPass
            reader_partial_only = $audit.PartialReaderPass
            partial_reader_with_visible_geometry = $audit.PartialVisiblePass
            rendered_visible_geometry_other = $audit.RenderedVisiblePass
            rendered_bitmap_or_other = $audit.RenderedBitmapPass
            textured_rendering_verified = $audit.TexturedYes
        }
        BlankPngPixelDetection = [ordered]@{
            PngEvidenceMapSupplied = ($audit.PngChecked -gt 0)
            Checked = $audit.PngChecked
            Blank = $audit.PngBlank
            Rendered = $audit.PngRendered
            BlankIds = @($audit.BlankIds)
            Note = 'Preview probe deletes each temporary PNG and the manifest stores no output path. Pixel blank state is not checked for the 94,684 preview-pass rows unless -PngEvidenceCsv is supplied. The 3 background-only PNG passes from the 2026-12-25 supplement are revoked in the scoped manifest as no visible pixels.'
        }
        RevokedBackgroundOnlyPasses = [ordered]@{ Count = $audit.RevokedIds.Count; ResourceIds = @($audit.RevokedIds) }
        ManifestPassTotals = [ordered]@{ Canonical = $audit.CanonicalPassCount; Scoped = $audit.ScopedPassCount; Total = $audit.TotalManifestPass; PreviousUnscoped = $audit.PreviousUnscopedCount }
    }
    MapAssembledUnit = [ordered]@{ AreasSurveyed = $mapAreasSurveyed; ExportedAreas = ($mapPass + $mapMissing); FailedAreas = $mapFail; LedgerMapRows = $audit.AssembledArea; DistinctLedgerMapAreas = $audit.DistinctMapAreas }
}

if ($verdict -eq 'PASS') { Write-Output 'Verdict: PASS' } else { Write-Output ('Verdict: FAIL (' + $violations.Count + ' violations)') }
Write-Output ('Ledger rows=' + $audit.Rows + ' nonGap=' + $audit.NonGap + ' gap=' + $audit.Gap)
Write-Output ('Capability resource_discovery pass=' + $audit.DiscoveryYes)
Write-Output ('Capability raw_extraction pass=' + $audit.RawYes)
Write-Output ('Capability structural_decoding pass=' + $audit.StructuralPass + ' partial=' + $audit.StructuralPartial + ' notRun=' + $audit.StructuralNotRun)
Write-Output ('Capability geometry_rendering pass=' + $audit.GeometryYes + ' flatShadedOnly=' + $audit.FlatShadedYes)
Write-Output ('Capability textured_rendering pass=' + $audit.TexturedYes + ' materialNo=' + $audit.MaterialNo + ' notVerified=' + $audit.MaterialNotVerified + ' notApplicable=' + $audit.MaterialNA)
Write-Output ('Capability animation_compatibility pass=0 stillFrameNo=' + $audit.AnimationNo + ' notVerified=' + $audit.AnimationNotVerified)
Write-Output ('Capability common_format_export pass=' + $audit.CommonYes + ' no=' + $audit.CommonNo + ' notRun=' + $audit.CommonNotRun + ' gap=' + $audit.CommonNA)
Write-Output ('Capability export_fidelity pass=0 status=not_run')
Write-Output ('Capability production_gui_accessibility pass=' + $audit.GuiYes + ' notVerified=' + $audit.GuiNotVerified)
Write-Output ('Capability independent_verification pass=' + $audit.HashYes)
Write-Output ('Capability semantic_naming equipment=' + $eqDefs + ' items=' + $itDefs + ' verifiedNameEntriesEquipmentItem=' + $verifiedNameEntries)
Write-Output ('Capability resource_relationship_resolution equipmentVerified=' + $eqVerified + ' itemVerified=' + $itVerified + ' equipmentInferred=' + $eqInferred + ' itemInferred=' + $itInferred)
Write-Output ('Preview before: yes=' + $audit.PreviewYes + ' no=' + $audit.PreviewNo + ' (non-gap=' + $audit.PreviewNoNonGap + ', gap=' + $audit.PreviewNoGap + ')')
Write-Output ('Preview after: gap_not_applicable=' + $audit.GapNotApplicable + ' assembled_area_unit=' + $audit.AssembledArea + ' empty_geometry=' + $audit.EmptyGeometry + ' (zero_triangles=' + $audit.EmptyZeroTriangles + ', no_visible_pixels=' + $audit.EmptyNoVisiblePixels + ') blank_png=' + $audit.BlankPng + ' flat_shaded_only_in_preview_no=0 other_named_refusal=' + $audit.OtherNamedRefusal + ' unclassified=' + $audit.Unclassified)
Write-Output ('Preview yes states: geometry_only_flat_shaded=' + $audit.FlatShadedYes + ' reader_only=' + $audit.ReaderOnlyPass + ' reader_partial_only=' + $audit.PartialReaderPass + ' partial_reader_with_visible_geometry=' + $audit.PartialVisiblePass + ' rendered_visible_other=' + $audit.RenderedVisiblePass + ' rendered_bitmap_or_other=' + $audit.RenderedBitmapPass + ' textured_verified=' + $audit.TexturedYes)
Write-Output ('Blank PNG pixel detection: checked=' + $audit.PngChecked + ' blank=' + $audit.PngBlank + ' rendered=' + $audit.PngRendered + ' revoked_background_only_passes=' + $audit.RevokedIds.Count)
Write-Output ('Map assembled unit: areasSurveyed=' + $mapAreasSurveyed + ' exportedAreas=' + ($mapPass + $mapMissing) + ' failedAreas=' + $mapFail + ' ledgerMapRows=' + $audit.AssembledArea + ' distinctAreas=' + $audit.DistinctMapAreas)
foreach ($v in $violations) { Write-Output ('VIOLATION ' + $v) }

if (![string]::IsNullOrWhiteSpace($ReportPath)) {
    $json = $report | ConvertTo-Json -Depth 12
    $dir = Split-Path -Parent $ReportPath
    if ($dir.Length -gt 0 -and !(Test-Path -LiteralPath $dir)) { [void](New-Item -ItemType Directory -Path $dir -Force) }
    [IO.File]::WriteAllText($ReportPath, $json, (New-Object System.Text.UTF8Encoding($false)))
    Write-Output ('Report written: ' + $ReportPath)
}

if ($verdict -ne 'PASS') { exit 1 }
exit 0
