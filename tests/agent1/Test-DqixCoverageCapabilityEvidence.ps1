<# .SYNOPSIS
Self-test for Verify-DqixCoverageCapabilityEvidence.ps1.

.DESCRIPTION
Builds synthetic ledgers and PNG files in a temp folder and runs the verifier
as a child PowerShell process. It checks:
  - a ledger with valid evidence passes;
  - each claimed pass without evidence fails with the expected violation;
  - PNG pixel classification detects all-transparent and single flat colour
    images as blank, and a two-colour image as rendered;
  - a preview pass whose PNG pixels are blank fails.
It does not edit the real ledger or summary.
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$RepoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$Verifier = Join-Path $PSScriptRoot 'Verify-DqixCoverageCapabilityEvidence.ps1'
$ManifestPath = Join-Path $RepoRoot 'docs\workbench\manifests\agent2-preview-manifest.csv'
if (!(Test-Path -LiteralPath $Verifier -PathType Leaf)) { throw ('Verifier is missing: ' + $Verifier) }
if (!(Test-Path -LiteralPath $ManifestPath -PathType Leaf)) { throw ('Preview manifest is missing: ' + $ManifestPath) }

Add-Type -AssemblyName System.Drawing

$tempDir = Join-Path $env:TEMP ('agent1-cap-selftest-' + [guid]::NewGuid().ToString('N'))
[void](New-Item -ItemType Directory -Path $tempDir -Force)
$script:Checks = 0
function Assert-True([bool]$Condition, [string]$Message) {
    $script:Checks++
    if (!$Condition) { throw ('SELF-TEST FAIL: ' + $Message) }
}

try {
    # Find one real canonical preview-manifest pass row with a reader preview kind.
    $readerRow = $null
    $lines = New-Object System.Collections.Generic.List[string]
    $in = [IO.File]::OpenText($ManifestPath)
    try {
        $header = $in.ReadLine()
        $lines.Add($header)
        $cols = $header.TrimStart([char]0xFEFF).Split(',')
        $ridI = [Array]::IndexOf($cols, 'resource_id')
        $shaI = [Array]::IndexOf($cols, 'content_sha256')
        $statusI = [Array]::IndexOf($cols, 'status')
        $kindI = [Array]::IndexOf($cols, 'preview_kind')
        $pathI = [Array]::IndexOf($cols, 'original_path')
        $familyI = [Array]::IndexOf($cols, 'family')
        $n = 0
        while ($n -lt 20000 -and !$in.EndOfStream) {
            $line = $in.ReadLine()
            $n++
            $parts = $line.Split(',')
            if ($parts.Length -gt $kindI -and $parts[$statusI] -eq 'pass' -and $parts[$kindI] -eq 'text-table-parsed') {
                $readerRow = [ordered]@{
                    rid = $parts[$ridI]
                    sha = $parts[$shaI]
                    path = $parts[$pathI]
                    family = $parts[$familyI]
                    kind = $parts[$kindI]
                }
                break
            }
        }
    } finally { $in.Close() }
    if ($null -eq $readerRow) { throw 'Could not find a reader pass row in the canonical preview manifest' }

    $columns = @(
        'schema_version','resource_id','content_sha256','original_path','family','non_gap',
        'discovery','source_bytes_resolved','classification','routing','metadata','hex_inspection',
        'raw_export','raw_export_hash_match','hash_verification','preview','preview_family_run',
        'converted_export','converted_export_common_format','gui_verification','failure','failure_reason',
        'evidence_refs','not_applicable_reason','proof_reader_evidence','proof_visible_geometry',
        'proof_material_binding','proof_animation_playback','proof_gui_opening'
    )
    function Csv([string]$v) {
        if ($v.Contains(',') -or $v.Contains('"') -or $v.Contains("`n")) { return '"' + $v.Replace('"', '""') + '"' }
        return $v
    }
    function New-Row([hashtable]$Overrides) {
        $row = @{}
        foreach ($c in $columns) { $row[$c] = '' }
        $row['schema_version'] = '2'
        foreach ($k in $Overrides.Keys) { $row[$k] = [string]$Overrides[$k] }
        return $row
    }
    function Write-Ledger([string]$Path, $Rows) {
        $sb = New-Object System.Text.StringBuilder
        [void]$sb.AppendLine(($columns -join ','))
        foreach ($r in $Rows) {
            $vals = @()
            foreach ($c in $columns) { $vals += (Csv ([string]$r[$c])) }
            [void]$sb.AppendLine(($vals -join ','))
        }
        [IO.File]::WriteAllText($Path, $sb.ToString(), (New-Object System.Text.UTF8Encoding($false)))
    }
    function Invoke-Verifier([string]$Ledger, [string]$PngCsv) {
        $pargs = @('-NoProfile','-STA','-ExecutionPolicy','Bypass','-File',$Verifier,'-LedgerPath',$Ledger,'-SkipSummary','-SyntheticSubset')
        if ($PngCsv.Length -gt 0) { $pargs += @('-PngEvidenceCsv',$PngCsv) }
        $out = & powershell.exe @pargs 2>&1 | Out-String
        return @{ Code = $LASTEXITCODE; Out = $out }
    }

    $gapRow = New-Row @{
        resource_id='gap:1'; content_sha256=('0' * 64); original_path='gap/pad.bin'; family='unreferenced'; non_gap='0';
        discovery='no'; source_bytes_resolved='no'; classification='no'; routing='no'; metadata='not_measured'; hex_inspection='not_measured';
        raw_export='not_measured'; raw_export_hash_match='not_measured'; hash_verification='not_measured'; preview='no'; preview_family_run='not_measured';
        converted_export='no'; converted_export_common_format='not_applicable'; gui_verification='not_verified'; failure='no'; failure_reason='';
        evidence_refs=''; not_applicable_reason='erased-0xFF inter-file alignment padding to 512-byte file boundary';
        proof_reader_evidence='not_applicable'; proof_visible_geometry='not_applicable'; proof_material_binding='not_applicable';
        proof_animation_playback='not_applicable'; proof_gui_opening='not_applicable'
    }
    $validOverrides = @{
        resource_id=$readerRow.rid; content_sha256=$readerRow.sha; original_path=$readerRow.path; family=$readerRow.family; non_gap='1';
        discovery='yes'; source_bytes_resolved='yes'; classification='yes'; routing='yes'; metadata='not_measured'; hex_inspection='not_measured';
        raw_export='yes'; raw_export_hash_match='yes'; hash_verification='yes'; preview='yes'; preview_family_run='not_measured';
        converted_export='yes'; converted_export_common_format='yes'; gui_verification='not_verified'; failure='no'; failure_reason='';
        evidence_refs='inv;route;raw-export;raw-agent1-manifest;preview-agent2;export-agent2'; not_applicable_reason='';
        proof_reader_evidence='yes'; proof_visible_geometry='no'; proof_material_binding='not_verified';
        proof_animation_playback='not_verified'; proof_gui_opening='not_verified'
    }
    $validRow = New-Row $validOverrides
    $validLedger = Join-Path $tempDir 'valid.csv'
    Write-Ledger $validLedger @($gapRow, $validRow)

    $res = Invoke-Verifier $validLedger ''
    Assert-True ($res.Code -eq 0) ('valid synthetic ledger should pass; output: ' + $res.Out)

    # PNG pixel classifier: transparent, flat colour, two-colour rendered.
    $pngTransparent = Join-Path $tempDir 'transparent.png'
    $pngFlat = Join-Path $tempDir 'flat.png'
    $pngRendered = Join-Path $tempDir 'rendered.png'
    $bmp = New-Object System.Drawing.Bitmap 16, 16
    $g = [System.Drawing.Graphics]::FromImage($bmp); $g.Clear([System.Drawing.Color]::Transparent); $g.Dispose()
    $bmp.Save($pngTransparent, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    $bmp = New-Object System.Drawing.Bitmap 16, 16
    $g = [System.Drawing.Graphics]::FromImage($bmp); $g.Clear([System.Drawing.Color]::FromArgb(255, 40, 40, 40)); $g.Dispose()
    $bmp.Save($pngFlat, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    $bmp = New-Object System.Drawing.Bitmap 16, 16
    $g = [System.Drawing.Graphics]::FromImage($bmp); $g.Clear([System.Drawing.Color]::Black); $g.Dispose()
    $bmp.SetPixel(8, 8, [System.Drawing.Color]::White)
    $bmp.Save($pngRendered, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()

    function Write-PngMap([string]$Path, [string]$Rid, [string]$Png) {
        [IO.File]::WriteAllText($Path, "resource_id,png_path`r`n$Rid,$Png`r`n", (New-Object System.Text.UTF8Encoding($false)))
    }
    $pngCsvRendered = Join-Path $tempDir 'png-rendered.csv'
    Write-PngMap $pngCsvRendered $readerRow.rid $pngRendered
    $res = Invoke-Verifier $validLedger $pngCsvRendered
    Assert-True ($res.Code -eq 0) ('rendered PNG should pass; output: ' + $res.Out)

    $pngCsvFlat = Join-Path $tempDir 'png-flat.csv'
    Write-PngMap $pngCsvFlat $readerRow.rid $pngFlat
    $res = Invoke-Verifier $validLedger $pngCsvFlat
    Assert-True ($res.Code -ne 0 -and $res.Out -match 'blank_png') ('flat colour PNG must fail as blank_png; output: ' + $res.Out)

    $pngCsvTransparent = Join-Path $tempDir 'png-transparent.csv'
    Write-PngMap $pngCsvTransparent $readerRow.rid $pngTransparent
    $res = Invoke-Verifier $validLedger $pngCsvTransparent
    Assert-True ($res.Code -ne 0 -and $res.Out -match 'blank_png') ('all-transparent PNG must fail as blank_png; output: ' + $res.Out)

    # Mutation checks: each claim without evidence must fail with its named capability.
    $mutations = @(
        @{ Name='gui_yes'; Field='gui_verification'; Value='yes'; Expect='production_gui_accessibility' },
        @{ Name='proof_gui_yes'; Field='proof_gui_opening'; Value='yes'; Expect='production_gui_accessibility' },
        @{ Name='material_yes'; Field='proof_material_binding'; Value='yes'; Expect='textured_rendering' },
        @{ Name='animation_yes'; Field='proof_animation_playback'; Value='yes'; Expect='animation_compatibility' },
        @{ Name='reader_no'; Field='proof_reader_evidence'; Value='no'; Expect='proof_state' },
        @{ Name='raw_no_match'; Field='raw_export_hash_match'; Value='no'; Expect='raw_extraction' },
        @{ Name='common_no_token'; Field='evidence_refs'; Value='inv;route;raw-agent1-manifest'; Expect='common_format_export' }
    )
    foreach ($m in $mutations) {
        $o = @{}
        foreach ($k in $validOverrides.Keys) { $o[$k] = $validOverrides[$k] }
        $o[$m.Field] = $m.Value
        $badRow = New-Row $o
        $path = Join-Path $tempDir ($m.Name + '.csv')
        Write-Ledger $path @($gapRow, $badRow)
        $res = Invoke-Verifier $path ''
        Assert-True ($res.Code -ne 0 -and $res.Out -match $m.Expect) ('mutation ' + $m.Name + ' must fail with ' + $m.Expect + '; output: ' + $res.Out)
    }

    # Preview yes with a resource id that has no manifest pass row.
    $o = @{}
    foreach ($k in $validOverrides.Keys) { $o[$k] = $validOverrides[$k] }
    $o['resource_id'] = 'fake:999999'
    $badPath = Join-Path $tempDir 'fake-preview.csv'
    Write-Ledger $badPath @($gapRow, (New-Row $o))
    $res = Invoke-Verifier $badPath ''
    Assert-True ($res.Code -ne 0 -and $res.Out -match 'preview:') ('preview=yes without manifest pass row must fail; output: ' + $res.Out)

    Write-Output ('SELF-TEST PASS checks=' + $script:Checks)
    exit 0
}
finally {
    try { if (Test-Path -LiteralPath $tempDir) { Remove-Item -LiteralPath $tempDir -Recurse -Force } } catch { }
}
