<# .SYNOPSIS
Checks the Jay converted-export definition and the converted_export_common_format column.

.DESCRIPTION
ROM-free check over the repository files. It verifies that:
- the ledger CSV has the converted_export_common_format column after converted_export;
- the definition text (Jay's 2026-12-23 04:50 rule and the common-file-format
  examples) is recorded in the ledger summary Markdown and JSON, the manifest
  README, the generator and the measurement report;
- every row value is yes, no, not_run or not_applicable;
- summary totals and per-family counts match the ledger;
- every package row is yes or a named refusal: 8,191 of 8,193 rows have a
  proved common-format ZIP export and 2 zero-member GPC2 rows are named
  refusals; 0 preview-passing package rows lack a converted export;
- the measurement CSV and Markdown exist and agree on the total.

Exit code 0 means PASS; any failure throws and exits non-zero.
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$script:StartedAt = Get-Date
$checks = 0
function Assert-True([bool]$Condition, [string]$Message) {
    $script:checks++
    if (!$Condition) { throw ('CONVERTED EXPORT VERIFY FAILED: ' + $Message) }
}
function Read-Text([string]$Path) {
    if (!(Test-Path -LiteralPath $Path)) { throw ('missing file: ' + $Path) }
    return [IO.File]::ReadAllText($Path)
}

$RepoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$Workbench = Join-Path $RepoRoot 'docs\workbench'
$ledgerPath = Join-Path $Workbench 'coverage-ledger.csv'
$summaryMdPath = Join-Path $Workbench 'coverage-ledger-summary.md'
$summaryJsonPath = Join-Path $Workbench 'coverage-ledger-summary.json'
$manifestsReadme = Join-Path $Workbench 'manifests\README.md'
$generator = Join-Path $RepoRoot 'ci\Build-DqixCoverageLedger.ps1'
$measureMd = Join-Path $Workbench 'converted-export-measurement-2026-12-23.md'
$measureCsv = Join-Path $Workbench 'converted-export-measurement-2026-12-23.csv'

$needles = @(
    'exported instantly to a popular file format',
    'images to PNG',
    'models to glTF/GLB/OBJ',
    'audio to WAV/MIDI',
    'movies to MP4',
    'tables and text to CSV/JSON/TXT',
    'never counts'
)
foreach ($path in @($summaryMdPath, $summaryJsonPath, $manifestsReadme, $generator, $measureMd)) {
    $text = ((Read-Text $path) -replace '\s+', ' ') -replace '> ', ''
    foreach ($needle in $needles) { Assert-True ($text.Contains($needle)) ($path + ' is missing definition text: ' + $needle) }
    Assert-True ($text.Contains('Raw-copy export of the stored bytes')) ($path + ' lacks the raw-copy exclusion sentence')
    Assert-True ($text.Contains('converted_export_common_format')) ($path + ' does not name converted_export_common_format')
}
foreach ($path in @($summaryMdPath, $summaryJsonPath, $generator, $manifestsReadme, $measureMd)) {
    $text = Read-Text $path
    Assert-True ($text.Contains('separate, unrelated third-party MIDI editor') -or $text.Contains('3rd party midi editor')) ($path + ' lacks the third-party MIDI editor example')
}
foreach ($path in @($summaryJsonPath, $generator, $manifestsReadme, $measureMd)) {
    Assert-True (((Read-Text $path) -replace '\s+', ' ').Contains('Raw-copy export of the stored bytes never counts')) ($path + ' lacks the full raw-copy exclusion sentence')
}

$summary = (Read-Text $summaryJsonPath) | ConvertFrom-Json
$definition = [string]$summary.ConvertedExportCommonFormat.Definition
Assert-True ($definition.Contains('exported instantly to a popular file format')) 'summary ConvertedExportCommonFormat.Definition lacks Jay rule'
Assert-True ($definition.Contains('tables and text to CSV/JSON/TXT')) 'summary ConvertedExportCommonFormat.Definition lacks target examples'

Add-Type -AssemblyName Microsoft.VisualBasic
$expectedHeader = @('schema_version','resource_id','content_sha256','original_path','family','format','layer','size_bytes','non_gap','duplicate_occurrence','duplicate_of','extraction_availability','discovery','source_bytes_resolved','classification','classification_status','routing','route_outcome','route_target','metadata','hex_inspection','raw_export','raw_export_hash_match','hash_verification','preview','preview_family_run','converted_export','converted_export_common_format','gui_verification','failure','failure_reason','evidence_refs','not_applicable_reason')
$parser = New-Object Microsoft.VisualBasic.FileIO.TextFieldParser($ledgerPath)
$parser.TextFieldType = [Microsoft.VisualBasic.FileIO.FieldType]::Delimited
$parser.SetDelimiters(',')
$parser.HasFieldsEnclosedInQuotes = $true
$parser.TrimWhiteSpace = $false
$header = $parser.ReadFields()
Assert-True ($header.Count -eq $expectedHeader.Count) ('ledger header count ' + $header.Count + ', expected ' + $expectedHeader.Count)
for ($i = 0; $i -lt $expectedHeader.Count; $i++) { Assert-True ($header[$i] -eq $expectedHeader[$i]) ('ledger header column ' + $i + ' is ' + $header[$i] + ', expected ' + $expectedHeader[$i]) }
$col = @{}
for ($i = 0; $i -lt $header.Count; $i++) { $col[$header[$i]] = $i }
$iC = $col['converted_export_common_format']; $iFam = $col['family']; $iPrev = $col['preview']; $iPath = $col['original_path']; $iRid = $col['resource_id']; $iReason = $col['failure_reason']
$counts = @{ yes = 0; no = 0; not_run = 0; not_applicable = 0 }
$famYes = @{}; $famNo = @{}; $famRun = @{}; $famNa = @{}
$rows = 0; $pkgRows = 0; $pkgPreview = 0; $pkgYes = 0; $pkgNo = 0; $pkgPreviewNoExport = 0; $dataTableYes = 0; $dataTableNo = 0; $texYes = 0; $texNo = 0
$dtRefusalLedger = @{}; $tmRefusalLedger = @{}; $pkgRefusalLedger = @{}; $completionRefusalLedger = @{}; $noLedger = @{}
while (!$parser.EndOfData) {
    $f = $parser.ReadFields()
    if ($null -eq $f) { continue }
    $rows++
    $v = $f[$iC]
    Assert-True ($v -eq 'yes' -or $v -eq 'no' -or $v -eq 'not_run' -or $v -eq 'not_applicable') ('row ' + $rows + ' invalid converted_export_common_format ' + $v)
    $counts[$v] = [int]$counts[$v] + 1
    $fam = $f[$iFam]
    if (!$famYes.ContainsKey($fam)) { $famYes[$fam] = 0; $famNo[$fam] = 0; $famRun[$fam] = 0; $famNa[$fam] = 0 }
    if ($v -eq 'yes') { $famYes[$fam]++ } elseif ($v -eq 'no') { $famNo[$fam]++ } elseif ($v -eq 'not_run') { $famRun[$fam]++ } else { $famNa[$fam]++ }
    if ($fam -eq 'package') {
        $pkgRows++
        if ($f[$iPrev] -eq 'yes') { $pkgPreview++; if ($v -ne 'yes') { $pkgPreviewNoExport++ } }
        if ($v -eq 'yes') { $pkgYes++ } elseif ($v -eq 'no') { $pkgNo++; $pkgRefusalLedger[$f[$iRid]] = $f[$iReason] }
    }
    if ($fam -eq 'data-table') { if ($v -eq 'yes') { $dataTableYes++ } elseif ($v -eq 'no') { $dataTableNo++; $dtRefusalLedger[$f[$iRid]] = $f[$iReason] } }
    if ($fam -eq 'texture-member') { if ($v -eq 'yes') { $texYes++ } elseif ($v -eq 'no') { $texNo++; $tmRefusalLedger[$f[$iRid]] = $f[$iReason] } }
    if ($v -eq 'no') { $noLedger[$f[$iRid]] = 1 }
    if ($fam -eq 'unreferenced') { Assert-True ($v -eq 'not_applicable') 'unreferenced row must be not_applicable' }
    if ($v -eq 'not_applicable' -and $fam -ne 'unreferenced') { Assert-True ($fam -eq 'unknown' -and $f[$iPath].Contains('.svn/')) ('non-gap not_applicable row is not an .svn metadata row: ' + $f[$iRid]) }
    if (@('battle-action','collision','event-script','script','unknown','map','font') -contains $fam) {
        if ($v -eq 'not_run') { Assert-True $false ('coverage-completion family row is still not_run: ' + $f[$iRid]) }
        if ($v -eq 'no') { $completionRefusalLedger[$f[$iRid]] = $f[$iReason] }
    }
}
$parser.Close()

Assert-True ($rows -eq 104031) ('ledger rows ' + $rows + ', expected 104031')
Assert-True ($counts['yes'] -eq 93970) ('yes total ' + $counts['yes'] + ', expected 93970')
Assert-True ($counts['no'] -eq 2598) ('no total ' + $counts['no'] + ', expected 2598')
Assert-True ($counts['not_run'] -eq 0) ('not_run total ' + $counts['not_run'] + ', expected 0')
Assert-True ($counts['not_applicable'] -eq 7463) ('not_applicable total ' + $counts['not_applicable'] + ', expected 7463')
Assert-True (($counts['yes'] + $counts['no'] + $counts['not_run'] + $counts['not_applicable']) -eq 104031) 'status totals do not add to 104031'
Assert-True ($pkgRows -eq 8193) ('package rows ' + $pkgRows + ', expected 8193')
Assert-True ($pkgPreview -eq 8191) ('package preview yes ' + $pkgPreview + ', expected 8191')
Assert-True ($pkgYes -eq 8191) ('package converted-export yes ' + $pkgYes + ', expected 8191 of 8193 rows')
Assert-True ($pkgNo -eq 2) ('package converted-export no ' + $pkgNo + ', expected 2 zero-member GPC2 refusals')
Assert-True ($pkgPreviewNoExport -eq 0) ('preview-passing package rows without a converted export ' + $pkgPreviewNoExport + ', expected 0')
Assert-True ($dataTableYes -eq 289) ('data-table yes ' + $dataTableYes + ', expected 289 (224 text + 19 typed + 46 parsed NAT)')
Assert-True ($dataTableNo -eq 14) ('data-table no ' + $dataTableNo + ', expected 14 named refusals')
Assert-True ($texYes -eq 5205) ('texture-member yes ' + $texYes + ', expected 5205')
Assert-True ($texNo -eq 404) ('texture-member no ' + $texNo + ', expected 404 named refusals')
Assert-True (((@($pkgRefusalLedger.Keys) | Sort-Object) -join ',') -eq 'fat:6638,fat:7487') 'package ledger refusals are not the two zero-member GPC2 rows'
foreach ($k in $pkgRefusalLedger.Keys) {
    Assert-True ($pkgRefusalLedger[$k] -match 'no members') ('package ledger refusal lacks the zero-member reason: ' + $k)
}

$cf = $summary.ConvertedExportCommonFormat
foreach ($v in @('yes','no','not_run','not_applicable')) { Assert-True ([int]$cf.CountsAllRows.$v -eq [int]$counts[$v]) ('summary all-row ' + $v + ' does not match ledger') }
Assert-True ([int]$cf.Package.Rows -eq 8193) 'summary package rows is not 8193'
Assert-True ([int]$cf.Package.PreviewYes -eq 8191) 'summary package preview yes is not 8191'
Assert-True ([int]$cf.Package.ConvertedExportYes -eq 8191) 'summary package converted-export yes is not 8191'
Assert-True ([int]$cf.Package.PreviewPassingWithoutConvertedExport -eq 0) 'summary package preview-passing rows without converted export is not 0'
foreach ($prop in $cf.Families.PSObject.Properties) {
    $fam = $prop.Name; $fs = $prop.Value
    Assert-True ([int]$fs.Yes -eq [int]$famYes[$fam]) ('summary ' + $fam + ' yes does not match ledger')
    Assert-True ([int]$fs.No -eq [int]$famNo[$fam]) ('summary ' + $fam + ' no does not match ledger')
    Assert-True ([int]$fs.NotRun -eq [int]$famRun[$fam]) ('summary ' + $fam + ' not_run does not match ledger')
    Assert-True ([int]$fs.NotApplicable -eq [int]$famNa[$fam]) ('summary ' + $fam + ' not_applicable does not match ledger')
}

$m = Import-Csv -LiteralPath $measureCsv
$mYes = 0; $mNo = 0; $mRun = 0; $mNa = 0
foreach ($r in $m) { $mYes += [int]$r.converted_export_common_format_yes; $mNo += [int]$r.converted_export_common_format_no; $mRun += [int]$r.converted_export_common_format_not_run; $mNa += [int]$r.converted_export_common_format_not_applicable }
Assert-True ($mYes -eq 95564 -and $mNo -eq 739 -and $mRun -eq 0 -and $mNa -eq 7728) 'measurement CSV totals do not match the ledger'
$mBattle = $m | Where-Object { $_.family -eq 'battle-action' }
Assert-True ([int]$mBattle.rows -eq 1011 -and [int]$mBattle.converted_export_common_format_yes -eq 1011 -and [int]$mBattle.converted_export_common_format_no -eq 0) 'measurement CSV battle-action row does not match 1011 yes / 0 no'
$mCollision = $m | Where-Object { $_.family -eq 'collision' }
Assert-True ([int]$mCollision.rows -eq 1178 -and [int]$mCollision.converted_export_common_format_yes -eq 1178 -and [int]$mCollision.converted_export_common_format_no -eq 0) 'measurement CSV collision row does not match 1178 yes / 0 no'
$mEvent = $m | Where-Object { $_.family -eq 'event-script' }
Assert-True ([int]$mEvent.rows -eq 736 -and [int]$mEvent.converted_export_common_format_yes -eq 736 -and [int]$mEvent.converted_export_common_format_no -eq 0) 'measurement CSV event-script row does not match 736 yes / 0 no'
$mScript = $m | Where-Object { $_.family -eq 'script' }
Assert-True ([int]$mScript.rows -eq 1068 -and [int]$mScript.converted_export_common_format_yes -eq 1068 -and [int]$mScript.converted_export_common_format_no -eq 0) 'measurement CSV script row does not match 1068 yes / 0 no'
$mUnknown = $m | Where-Object { $_.family -eq 'unknown' }
Assert-True ([int]$mUnknown.rows -eq 1111 -and [int]$mUnknown.converted_export_common_format_yes -eq 586 -and [int]$mUnknown.converted_export_common_format_no -eq 260 -and [int]$mUnknown.converted_export_common_format_not_applicable -eq 265) 'measurement CSV unknown row does not match 586 yes / 260 no / 265 not_applicable'
$mMap = $m | Where-Object { $_.family -eq 'map' }
Assert-True ([int]$mMap.rows -eq 667 -and [int]$mMap.converted_export_common_format_yes -eq 657 -and [int]$mMap.converted_export_common_format_no -eq 10 -and [int]$mMap.converted_export_common_format_not_run -eq 0) 'measurement CSV map row does not match 657 yes / 10 no / 0 not_run'
$mFont = $m | Where-Object { $_.family -eq 'font' }
Assert-True ([int]$mFont.rows -eq 25 -and [int]$mFont.converted_export_common_format_yes -eq 24 -and [int]$mFont.converted_export_common_format_no -eq 1 -and [int]$mFont.converted_export_common_format_not_run -eq 0) 'measurement CSV font row does not match 24 yes / 1 no / 0 not_run'
$mCode = $m | Where-Object { $_.family -eq 'code' }
$mMinimapManifest = $m | Where-Object { $_.family -eq 'minimap-manifest' }
$mRomRegion = $m | Where-Object { $_.family -eq 'rom-region' }
$mScreenLayer = $m | Where-Object { $_.family -eq 'screen-layer' }
Assert-True ([int]$mCode.rows -eq 42 -and [int]$mCode.converted_export_common_format_yes -eq 42 -and [int]$mCode.converted_export_common_format_no -eq 0) 'measurement CSV code row does not match 42 yes / 0 no'
Assert-True ([int]$mMinimapManifest.rows -eq 3 -and [int]$mMinimapManifest.converted_export_common_format_yes -eq 0 -and [int]$mMinimapManifest.converted_export_common_format_no -eq 3) 'measurement CSV minimap-manifest row does not match 0 yes / 3 no'
Assert-True ([int]$mRomRegion.rows -eq 1 -and [int]$mRomRegion.converted_export_common_format_yes -eq 1 -and [int]$mRomRegion.converted_export_common_format_no -eq 0) 'measurement CSV rom-region row does not match 1 yes / 0 no'
Assert-True ([int]$mScreenLayer.rows -eq 38 -and [int]$mScreenLayer.converted_export_common_format_yes -eq 38 -and [int]$mScreenLayer.converted_export_common_format_no -eq 0) 'measurement CSV screen-layer row does not match 38 yes / 0 no'
$mText = $m | Where-Object { $_.family -eq 'text' }
Assert-True ([int]$mText.rows -eq 49041 -and [int]$mText.converted_export_common_format_yes -eq 49024 -and [int]$mText.converted_export_common_format_no -eq 17) 'measurement CSV text row does not match 49024 yes / 17 no'
$mPkg = $m | Where-Object { $_.family -eq 'package' }
Assert-True ([int]$mPkg.rows -eq 8193 -and [int]$mPkg.preview_yes -eq 8191 -and [int]$mPkg.converted_export_common_format_yes -eq 8191 -and [int]$mPkg.converted_export_common_format_no -eq 2) 'measurement CSV package row does not match 8191 yes / 2 no'
$mDt = $m | Where-Object { $_.family -eq 'data-table' }
Assert-True ([int]$mDt.rows -eq 303 -and [int]$mDt.converted_export_common_format_yes -eq 289 -and [int]$mDt.converted_export_common_format_no -eq 14) 'measurement CSV data-table row does not match 289 yes / 14 no'
$mTm = $m | Where-Object { $_.family -eq 'texture-member' }
Assert-True ([int]$mTm.rows -eq 5609 -and [int]$mTm.converted_export_common_format_yes -eq 5194 -and [int]$mTm.converted_export_common_format_no -eq 415) 'measurement CSV texture-member row does not match 5194 yes / 415 no'

$md = Read-Text $summaryMdPath
Assert-True ($md.Contains('## Converted export in a common file format (Jay definition, 2026-12-23)')) 'summary Markdown lacks the converted export section'
Assert-True ($md.Contains('8191 of 8193') -or $md.Contains('8,191 of 8,193')) 'summary Markdown lacks the package 8191 of 8193 line'
Assert-True ($md -notmatch 'Families with no converted export yet:[^\r\n]*`package`') 'summary Markdown still lists package as having no converted export'
Assert-True ($md -match 'PreviewPassingWithoutConvertedExport|preview-passing rows without a converted export|preview-passing package rows without a converted export') 'summary Markdown lacks the preview-passing package gap line'

# Package common-format proof manifest: 8,191 pass rows and the 2 zero-member GPC2 refusals.
$packageManifest = Join-Path $Workbench 'export-package-common-format-manifest-2026-12-23.tsv'
Assert-True (Test-Path -LiteralPath $packageManifest -PathType Leaf) 'package common-format manifest is missing'
$packageRows = @(Import-Csv -LiteralPath $packageManifest -Delimiter "`t")
$packagePass = @($packageRows | Where-Object { $_.status -eq 'pass' })
$packageRefused = @($packageRows | Where-Object { $_.status -eq 'refused' })
Assert-True ($packageRows.Count -eq 8193) ('package manifest rows ' + $packageRows.Count + ', expected 8193')
Assert-True ($packagePass.Count -eq 8191) ('package manifest passes ' + $packagePass.Count + ', expected 8191')
Assert-True ($packageRefused.Count -eq 2) ('package manifest refusals ' + $packageRefused.Count + ', expected 2')
foreach ($r in $packagePass) {
    Assert-True ($r.zip_reader -eq 'pass' -and $r.sevenzip_test -eq 'pass' -and $r.child_hashes -eq 'pass' -and $r.zip_sha256 -match '^[0-9a-f]{64}$' -and [int]$r.member_count -gt 0) ('package proof pass row lacks verification evidence: ' + $r.resource_id)
}
foreach ($r in $packageRefused) {
    Assert-True ($r.format -eq 'GPC2' -and [int]$r.member_count -eq 0 -and $r.header_hex -eq '47 50 43 32 00 00 05 00 06 00 07 00 00 00 00 00' -and $r.reason -match 'GPC2 package has 0 members and no member files to package' -and $r.reason -match ('inventory offset ' + [regex]::Escape([string]$r.offset))) ('package refusal row lacks exact evidence: ' + $r.resource_id)
}
Assert-True (@($packageRefused | Where-Object { $_.resource_id -eq 'fat:6638' -and $_.offset -eq '171801600' }).Count -eq 1) 'package refusal fat:6638 lacks its offset 171801600'
Assert-True (@($packageRefused | Where-Object { $_.resource_id -eq 'fat:7487' -and $_.offset -eq '198087680' }).Count -eq 1) 'package refusal fat:7487 lacks its offset 198087680'
Assert-True ([int]$famYes['package'] -eq 8191 -and [int]$famNo['package'] -eq 2) 'proved package family yes/no counts do not match 8191/2'

# Sound common-format proof manifests: per-row BEFF/SADL manifest and audio proof summary.
$soundManifest = Join-Path $Workbench 'export-sound-common-format-manifest-2026-12-23.tsv'
$audioProof = Join-Path $Workbench 'export-sound-common-format-audio-proof-2026-12-23.tsv'
Assert-True (Test-Path -LiteralPath $soundManifest -PathType Leaf) 'sound common-format manifest is missing'
Assert-True (Test-Path -LiteralPath $audioProof -PathType Leaf) 'audio proof manifest is missing'
$soundRows = @(Import-Csv -LiteralPath $soundManifest -Delimiter "`t")
$effPass = @($soundRows | Where-Object { $_.family -eq 'effect-table' -and $_.status -eq 'pass' })
$sadlPass = @($soundRows | Where-Object { $_.family -eq 'sound-defines' -and $_.status -eq 'pass' })
$sadlRefused = @($soundRows | Where-Object { $_.family -eq 'sound-defines' -and $_.status -eq 'refused' })
Assert-True ($soundRows.Count -eq 111) ('sound manifest rows ' + $soundRows.Count + ', expected 111')
Assert-True ($effPass.Count -eq 107) ('effect-table proof passes ' + $effPass.Count + ', expected 107')
Assert-True ($sadlPass.Count -eq 3) ('sound-defines proof passes ' + $sadlPass.Count + ', expected 3')
Assert-True ($sadlRefused.Count -eq 1) ('sound-defines proof refusals ' + $sadlRefused.Count + ', expected 1')
Assert-True ($sadlRefused[0].original_path -eq 'data/data/sound/sound_data.sadl') 'refused sound-defines row is not sound_data.sadl'
Assert-True ($sadlRefused[0].note -eq 'refused: no #def header.') 'refused sound-defines row lacks the exact refusal reason'
Assert-True ([int]$famYes['effect-table'] -eq 107 -and [int]$famYes['sound-defines'] -eq 3) 'proved sound family yes counts do not match 107 effect-table and 3 sound-defines'
$audioRows = @(Import-Csv -LiteralPath $audioProof -Delimiter "`t")
$midiRows = @($audioRows | Where-Object { $_.family -eq 'audio-midi' })
$midiTotal = 0; foreach ($r in $midiRows) { $midiTotal += [int]$r.files }
$anchorRow = @($midiRows | Where-Object { $_.source -like '*browser row*' })
Assert-True ($midiTotal -eq 1965) ('audio proof MIDI files ' + $midiTotal + ', expected 1965 (1964 sequences + browser anchor)')
Assert-True ($anchorRow.Count -eq 1 -and [int]$anchorRow[0].tracks -eq 17 -and [int]$anchorRow[0].notes -eq 8809) 'audio proof browser-row MIDI anchor lacks 17 tracks / 8,809 notes'
$wavTotal = 0; $wavFrames = [int64]0
foreach ($r in @($audioRows | Where-Object { $_.family -eq 'audio-wav' })) { $wavTotal += [int]$r.files; $wavFrames += [int64]$r.frames }
Assert-True ($wavTotal -eq 2104) ('audio proof WAV files ' + $wavTotal + ', expected 2104')
Assert-True ($wavFrames -eq 98959886) ('audio proof WAV frames ' + $wavFrames + ', expected 98959886')
Assert-True ($md.Contains('| effect-table | 107 | 107 |') -or $md.Contains('| effect-table | 107 |')) 'summary Markdown effect-table row lacks 107 rows'
Assert-True ($md -notmatch 'Families with no converted export yet:[^\r\n]*`effect-table`') 'summary Markdown still lists effect-table as having no converted export'
Assert-True ($md -notmatch 'Families with no converted export yet:[^\r\n]*`sound-defines`') 'summary Markdown still lists sound-defines as having no converted export'

# Data-table common-format proof manifest: 60 open rows, 46 parsed NAT CSV/JSON passes, 14 named refusals.
$dataTableManifest = Join-Path $Workbench 'export-data-table-common-format-manifest-2026-12-23.tsv'
$dataTableProof = Join-Path $Workbench 'export-data-table-common-format-proof-2026-12-23.tsv'
Assert-True (Test-Path -LiteralPath $dataTableManifest -PathType Leaf) 'data-table common-format manifest is missing'
Assert-True (Test-Path -LiteralPath $dataTableProof -PathType Leaf) 'data-table common-format proof TSV is missing'
$dtRows = @(Import-Csv -LiteralPath $dataTableManifest -Delimiter "`t")
$dtPass = @($dtRows | Where-Object { $_.status -eq 'pass' })
$dtRefused = @($dtRows | Where-Object { $_.status -eq 'refused' })
Assert-True ($dtRows.Count -eq 60) ('data-table common-format manifest rows ' + $dtRows.Count + ', expected 60')
Assert-True ($dtPass.Count -eq 46) ('data-table common-format passes ' + $dtPass.Count + ', expected 46')
Assert-True ($dtRefused.Count -eq 14) ('data-table common-format refusals ' + $dtRefused.Count + ', expected 14')
foreach ($r in $dtPass) {
    Assert-True ([int]$r.rows -gt 0 -and [int]$r.columns -gt 0 -and $r.csv_sha256 -match '^[0-9a-f]{64}$' -and $r.json_sha256 -match '^[0-9a-f]{64}$' -and $r.excel_check -match '^pass' -and $r.python_check -match '^pass') ('data-table pass row lacks CSV/JSON proof data: ' + $r.resource_id)
}
foreach ($r in $dtRefused) {
    Assert-True (-not [string]::IsNullOrWhiteSpace($r.reason)) ('data-table refusal lacks its ROM reason: ' + $r.resource_id)
    Assert-True ($dtRefusalLedger.ContainsKey($r.resource_id)) ('data-table refusal is not no in the ledger: ' + $r.resource_id)
    Assert-True ($dtRefusalLedger[$r.resource_id].Contains($r.reason)) ('data-table ledger failure_reason does not carry the ROM reason: ' + $r.resource_id)
}
Assert-True ($dtRefusalLedger.Count -eq 14) 'data-table ledger refusal map is not 14 rows'
foreach ($pair in @(@('enchab',5), @('itemdt',5), @('itemdt_b',1), @('itemdt_def',1), @('mons_info2',1), @('verinfo',1))) {
    $n = @($dtRefused | Where-Object { $_.family -eq $pair[0] }).Count
    Assert-True ($n -eq $pair[1]) ('data-table refusal family ' + $pair[0] + ' has ' + $n + ' rows, expected ' + $pair[1])
}
$dtProofRows = @(Import-Csv -LiteralPath $dataTableProof -Delimiter "`t")
$dtTotal = @($dtProofRows | Where-Object { $_.family -eq 'TOTAL' })
Assert-True ($dtTotal.Count -eq 1 -and [int]$dtTotal[0].open_rows -eq 60 -and [int]$dtTotal[0].export_pass -eq 46 -and [int]$dtTotal[0].refused -eq 14) 'data-table proof TSV TOTAL row is not 60/46/14'
Assert-True ($md -match '\| data-table \| 303 \| 289 \|[^\r\n]*\| 289 \| 14 \| 0 \| 0 \|') 'summary Markdown data-table row lacks 289 yes / 14 no'
Assert-True ($md -notmatch 'Families with no converted export yet:[^\r\n]*`data-table`') 'summary Markdown still lists data-table as having no converted export'


# Cov-gaps common-format proof manifest: 2,298 rows, 1,861 passes, 437 named refusals.
$cgManifest = Join-Path $Workbench 'export-cov-gaps-common-format-manifest-2026-12-25.tsv'
$cgProof = Join-Path $Workbench 'export-cov-gaps-proof-2026-12-25.tsv'
Assert-True (Test-Path -LiteralPath $cgManifest -PathType Leaf) 'cov-gaps common-format manifest is missing'
Assert-True (Test-Path -LiteralPath $cgProof -PathType Leaf) 'cov-gaps common-format proof TSV is missing'
$cgRows = @(Import-Csv -LiteralPath $cgManifest -Delimiter "`t")
$cgPass = @($cgRows | Where-Object { $_.status -eq 'pass' })
$cgRefused = @($cgRows | Where-Object { $_.status -eq 'refused' })
Assert-True ($cgRows.Count -eq 2298) ('cov-gaps manifest rows ' + $cgRows.Count + ', expected 2298')
Assert-True ($cgPass.Count -eq 1861) ('cov-gaps manifest passes ' + $cgPass.Count + ', expected 1861')
Assert-True ($cgRefused.Count -eq 437) ('cov-gaps manifest refusals ' + $cgRefused.Count + ', expected 437')
$cgPassIds = @{}
foreach ($r in $cgPass) {
    $cgPassIds[[string]$r.resource_id] = $r
    Assert-True (-not $noLedger.ContainsKey([string]$r.resource_id)) ('cov-gaps pass row is still no in the ledger: ' + $r.resource_id)
}
foreach ($r in $cgRefused) {
    Assert-True ($noLedger.ContainsKey([string]$r.resource_id)) ('cov-gaps refusal row is not no in the ledger: ' + $r.resource_id)
}
Assert-True (@($cgPass | Where-Object { $_.family -eq 'text' }).Count -eq 1435) 'cov-gaps text pass rows are not 1435'
Assert-True (@($cgPass | Where-Object { $_.family -eq 'texture-member' }).Count -eq 374) 'cov-gaps texture-member pass rows are not 374'
Assert-True (@($cgPass | Where-Object { $_.family -eq 'screen-layer' }).Count -eq 38) 'cov-gaps screen-layer pass rows are not 38'
Assert-True (@($cgRefused | Where-Object { $_.family -eq 'text' }).Count -eq 17) 'cov-gaps text refusal rows are not 17'
Assert-True (@($cgRefused | Where-Object { $_.family -eq 'texture-member' }).Count -eq 415) 'cov-gaps texture-member refusal rows are not 415'
Assert-True (@($cgPass | Where-Object { $_.family -eq 'animation' }).Count -eq 14) 'cov-gaps animation pass rows are not 14'
Assert-True (@($cgRefused | Where-Object { $_.family -eq 'animation' }).Count -eq 5) 'cov-gaps animation refusal rows are not 5'
$cgProofRows = @(Import-Csv -LiteralPath $cgProof -Delimiter "`t")
$cgPassSum = 0; $cgRefusedSum = 0
foreach ($pr in $cgProofRows) { $cgPassSum += [int]$pr.pass_rows; $cgRefusedSum += [int]$pr.refused_rows }
Assert-True ($cgPassSum -eq 1861 -and $cgRefusedSum -eq 437) ('cov-gaps proof TSV totals are ' + $cgPassSum + '/' + $cgRefusedSum + ', expected 1861/437')

# Remaining-family common-format proof manifest: 646 rows, 118 passes, 263 named refusals, 265 not_applicable.
$rfManifest = Join-Path $Workbench 'export-remaining-families-manifest-2026-12-25.tsv'
$rfProof = Join-Path $Workbench 'export-remaining-families-proof-2026-12-25.tsv'
Assert-True (Test-Path -LiteralPath $rfManifest -PathType Leaf) 'remaining-family manifest is missing'
Assert-True (Test-Path -LiteralPath $rfProof -PathType Leaf) 'remaining-family proof TSV is missing'
$rfRows = @(Import-Csv -LiteralPath $rfManifest -Delimiter "`t")
$rfPass = @($rfRows | Where-Object { $_.status -eq 'pass' })
$rfRefused = @($rfRows | Where-Object { $_.status -eq 'refused' })
$rfNa = @($rfRows | Where-Object { $_.status -eq 'not_applicable' })
Assert-True ($rfRows.Count -eq 646) ('remaining-family manifest rows ' + $rfRows.Count + ', expected 646')
Assert-True ($rfPass.Count -eq 118) ('remaining-family manifest passes ' + $rfPass.Count + ', expected 118')
Assert-True ($rfRefused.Count -eq 263) ('remaining-family manifest refusals ' + $rfRefused.Count + ', expected 263')
Assert-True ($rfNa.Count -eq 265) ('remaining-family manifest not_applicable ' + $rfNa.Count + ', expected 265')
foreach ($r in $rfPass) {
    Assert-True ($r.verifier -match '^python .*checks pass$' -and $r.output_sha256 -match '^[0-9a-f]{64}$' -and [int]$r.output_count -gt 0 -and $r.output_kind.Length -gt 0) ('remaining-family pass row lacks verification evidence: ' + $r.resource_id)
}
Assert-True (@($rfPass | Where-Object { $_.family -eq 'code' -and $_.output_kind -eq 'c' }).Count -eq 42) 'remaining-family code C-source pass rows are not 42'
Assert-True (@($rfPass | Where-Object { $_.family -eq 'rom-region' -and $_.output_kind -eq 'png+txt' }).Count -eq 1) 'remaining-family banner PNG/TXT pass rows are not 1'
Assert-True (@($rfPass | Where-Object { $_.family -eq 'unknown' -and $_.output_kind -eq 'csv+json' }).Count -eq 75) 'remaining-family tdata CSV/JSON pass rows are not 75'
Assert-True (@($rfRefused | Where-Object { $_.refusal_group -eq 'minimap-no-layout' }).Count -eq 3) 'remaining-family minimap refusal rows are not 3'
Assert-True (@($rfRefused | Where-Object { $_.refusal_group -eq 'placeholder-16b' }).Count -eq 250) 'remaining-family placeholder refusal rows are not 250'
Assert-True (@($rfRefused | Where-Object { $_.refusal_group -eq 'tdata-unproved-section-14-15' }).Count -eq 10) 'remaining-family tdata unproved-section refusal rows are not 10'
foreach ($r in $rfRefused) {
    Assert-True ($r.reason -match ('inventory offset ' + [regex]::Escape([string]$r.offset)) -and $r.reason -match ', header ' -and $r.reason -match ', format id ' -and $r.refusal_group.Length -gt 0) ('remaining-family refusal lacks offset/header/format evidence: ' + $r.resource_id)
    Assert-True ($noLedger.ContainsKey($r.resource_id)) ('remaining-family refusal is not no in the ledger: ' + $r.resource_id)
}
foreach ($r in ($rfRefused | Where-Object { $_.refusal_group -eq 'placeholder-16b' })) {
    Assert-True ($r.reason.Contains('headered 16-byte empty container') -and $r.reason.Contains('00000000100000000000000000000000')) ('placeholder refusal lacks exact headered empty container bytes: ' + $r.resource_id)
}
foreach ($r in ($rfRefused | Where-Object { $_.refusal_group -eq 'tdata-unproved-section-14-15' })) {
    Assert-True ($r.reason.Contains('tdata section 14') -or $r.reason.Contains('tdata section 15')) ('tdata unproved refusal does not name section 14/15: ' + $r.resource_id)
}
foreach ($r in $rfNa) {
    Assert-True ($r.original_path.Contains('.svn/') -and $r.reason.StartsWith('not_applicable:') -and $r.reason.Contains('rule svn-metadata')) ('remaining-family not_applicable row lacks the svn rule evidence: ' + $r.resource_id)
}
$rfProofRows = @(Import-Csv -LiteralPath $rfProof -Delimiter "`t")
$rfPassSum = 0; $rfRefuseSum = 0; $rfNaSum = 0
foreach ($pr in $rfProofRows) { $rfPassSum += [int]$pr.pass_rows; $rfRefuseSum += [int]$pr.refused_rows; $rfNaSum += [int]$pr.not_applicable_rows }
Assert-True ($rfPassSum -eq 118 -and $rfRefuseSum -eq 263 -and $rfNaSum -eq 265) ('remaining-family proof TSV totals are ' + $rfPassSum + '/' + $rfRefuseSum + '/' + $rfNaSum + ', expected 118/263/265')
Assert-True ($md -match '\| code \| 42 \| 0 \|[^\r\n]*\| 42 \| 0 \| 0 \| 0 \|') 'summary Markdown code row lacks 42 yes / 0 no'
Assert-True ($md -match '\| minimap-manifest \| 3 \| 0 \|[^\r\n]*\| 0 \| 3 \| 0 \| 0 \|') 'summary Markdown minimap-manifest row lacks 0 yes / 3 no'
Assert-True ($md -match '\| rom-region \| 1 \| 1 \|[^\r\n]*\| 1 \| 0 \| 0 \| 0 \|') 'summary Markdown rom-region row lacks 1 yes / 0 no'
Assert-True ($md -match '\| unknown \| 1111 \| 586 \|[^\r\n]*\| 586 \| 260 \| 0 \| 265 \|') 'summary Markdown unknown row lacks 586 yes / 260 no / 265 not_applicable'
Assert-True ($md -notmatch 'Families with no converted export yet:[^\r\n]*`code`') 'summary Markdown still lists code as having no converted export'
Assert-True ($md -notmatch 'Families with no converted export yet:[^\r\n]*`rom-region`') 'summary Markdown still lists rom-region as having no converted export'
Assert-True ($md -match 'Families with no converted export yet:[^\r\n]*`minimap-manifest`') 'summary Markdown no longer lists minimap-manifest as having no converted export'

# Texture-member common-format proof manifest: 5,609 rows, 4,820 passes, 789 named refusals in 4 groups.
$tmManifest = Join-Path $Workbench 'export-texture-member-common-format-manifest-2026-12-23.tsv'
$tmProof = Join-Path $Workbench 'export-texture-member-common-format-proof-2026-12-23.tsv'
Assert-True (Test-Path -LiteralPath $tmManifest -PathType Leaf) 'texture-member common-format manifest is missing'
Assert-True (Test-Path -LiteralPath $tmProof -PathType Leaf) 'texture-member common-format proof TSV is missing'
$tmRows = @(Import-Csv -LiteralPath $tmManifest -Delimiter "`t")
$tmPass = @($tmRows | Where-Object { $_.status -eq 'pass' })
$tmRefused = @($tmRows | Where-Object { $_.status -eq 'refused' })
Assert-True ($tmRows.Count -eq 5609) ('texture-member manifest rows ' + $tmRows.Count + ', expected 5609')
Assert-True ($tmPass.Count -eq 4820) ('texture-member manifest passes ' + $tmPass.Count + ', expected 4820')
Assert-True ($tmRefused.Count -eq 789) ('texture-member manifest refusals ' + $tmRefused.Count + ', expected 789')
Assert-True (@($tmPass | Where-Object { $_.export_kind -eq 'png' }).Count -eq 1168) 'texture-member PNG pass rows are not 1168'
Assert-True (@($tmPass | Where-Object { $_.export_kind -eq 'csv' }).Count -eq 3532) 'texture-member CSV pass rows are not 3532'
Assert-True (@($tmPass | Where-Object { $_.export_kind -eq 'csv+png' }).Count -eq 120) 'texture-member CSV+PNG pass rows are not 120'
foreach ($pair in @(@('NCGR no grid',224), @('BCFG header variants',126), @('BNSC pairing',291), @('BNCG palette',148))) {
    $n = @($tmRefused | Where-Object { $_.refusal_group -eq $pair[0] }).Count
    Assert-True ($n -eq $pair[1]) ('texture-member refusal group ' + $pair[0] + ' has ' + $n + ' rows, expected ' + $pair[1])
}
foreach ($r in $tmRefused) {
    Assert-True (-not [string]::IsNullOrWhiteSpace($r.reason)) ('texture-member refusal lacks its ROM reason: ' + $r.resource_id)
    Assert-True ($tmRefusalLedger.ContainsKey($r.resource_id) -or $cgPassIds.ContainsKey($r.resource_id)) ('texture-member refusal is neither no nor cov-gaps pass: ' + $r.resource_id)
    if ($tmRefusalLedger.ContainsKey($r.resource_id)) { Assert-True ($tmRefusalLedger[$r.resource_id].Contains($r.reason)) ('texture-member ledger failure_reason does not carry the ROM reason: ' + $r.resource_id) }
}
Assert-True ($tmRefusalLedger.Count -eq 404) 'texture-member ledger refusal map is not 404 rows'
$tmProofRows = @(Import-Csv -LiteralPath $tmProof -Delimiter "`t")
$tmTotal = @($tmProofRows | Where-Object { $_.format -eq 'TOTAL' })
Assert-True ($tmTotal.Count -eq 1 -and [int]$tmTotal[0].rows -eq 5609 -and [int]$tmTotal[0].export_pass -eq 4820 -and [int]$tmTotal[0].refused -eq 789) 'texture-member proof TSV TOTAL row is not 5609/4820/789'
foreach ($pair in @(@('NCGR',224,'NCGR no grid'), @('BCFG',126,'BCFG header variants'), @('BNSC',291,'BNSC pairing'), @('BNCG',148,'BNCG palette'))) {
    $pr = @($tmProofRows | Where-Object { $_.format -eq $pair[0] })
    Assert-True ($pr.Count -eq 1 -and [int]$pr[0].refused -eq $pair[1] -and $pr[0].refusal_group -eq $pair[2]) ('texture-member proof TSV refusal row ' + $pair[0] + ' does not match ' + $pair[1] + ' ' + $pair[2])
}
Assert-True ($md -match '\| texture-member \| 5609 \| 5200 \|[^\r\n]*\| 5205 \| 404 \| 0 \| 0 \|') 'summary Markdown texture-member row lacks 5205 yes / 404 no'
Assert-True ($md -match '\| screen-layer \| 38 \| 38 \|[^\r\n]*\| 38 \| 0 \| 0 \| 0 \|') 'summary Markdown screen-layer row lacks 38 yes / 0 no'
Assert-True ($md -match '\| text \| 49041 \| 49024 \|[^\r\n]*\| 49024 \| 17 \| 0 \| 0 \|') 'summary Markdown text row lacks 49024 yes / 17 no'
Assert-True ($md -notmatch 'Families with no converted export yet:[^\r\n]*`texture-member`') 'summary Markdown still lists texture-member as having no converted export'

# Coverage-completion common-format proof manifest: 5,185 passes and 611 named refusals in 6 groups.
$completionManifest = Join-Path $Workbench 'export-coverage-completion-manifest-2026-12-23.tsv'
$completionProof = Join-Path $Workbench 'export-coverage-completion-proof-2026-12-23.tsv'
Assert-True (Test-Path -LiteralPath $completionManifest -PathType Leaf) 'coverage-completion manifest is missing'
Assert-True (Test-Path -LiteralPath $completionProof -PathType Leaf) 'coverage-completion proof summary is missing'
$compRows = @(Import-Csv -LiteralPath $completionManifest -Delimiter "`t")
$compPass = @($compRows | Where-Object { $_.status -eq 'pass' })
$compRefused = @($compRows | Where-Object { $_.status -eq 'refused' })
Assert-True ($compRows.Count -eq 5796) ('coverage-completion manifest rows ' + $compRows.Count + ', expected 5796')
Assert-True ($compPass.Count -eq 5185) ('coverage-completion manifest passes ' + $compPass.Count + ', expected 5185')
Assert-True ($compRefused.Count -eq 611) ('coverage-completion manifest refusals ' + $compRefused.Count + ', expected 611')
foreach ($r in $compPass) {
    Assert-True ($r.verifier -match '^python .*checks pass$' -and $r.output_sha256 -match '^[0-9a-f]{64}$' -and [int]$r.output_count -gt 0 -and $r.output_kind.Length -gt 0) ('coverage-completion pass row lacks verification evidence: ' + $r.resource_id)
}
foreach ($r in $compRefused) {
    Assert-True ($r.reason -match ('inventory offset ' + [regex]::Escape([string]$r.offset)) -and $r.reason -match ', header ' -and $r.reason -match ', format id ' -and $r.refusal_group.Length -gt 0) ('coverage-completion refusal row lacks offset/header/format evidence: ' + $r.resource_id)
    if ($r.refusal_group -eq 'svn-metadata') {
        Assert-True ($famNa['unknown'] -ge 265) 'svn refusal rows must now be not_applicable'
    } elseif ($r.refusal_group -eq 'tmap-tdata-countoffset' -and $r.original_path -notmatch '!(0014|0015)\.bin$') {
        Assert-True (-not $noLedger.ContainsKey($r.resource_id)) ('overridden tdata pass row is still no in the ledger: ' + $r.resource_id)
    } else {
        Assert-True ($completionRefusalLedger.ContainsKey($r.resource_id)) ('coverage-completion refusal is not no in the ledger: ' + $r.resource_id)
        Assert-True ($completionRefusalLedger[$r.resource_id].Contains($r.reason)) ('coverage-completion ledger failure_reason does not carry the ROM reason: ' + $r.resource_id)
    }
}
Assert-True ($completionRefusalLedger.Count -eq 271) ('coverage-completion ledger refusal map is ' + $completionRefusalLedger.Count + ', expected 271 after remaining-family overrides')
foreach ($pair in @(@('placeholder-16b',250), @('svn-metadata',265), @('tmap-tdata-countoffset',85), @('MES-zero-glyphs',1), @('map-no-visible-model-geometry',2), @('map-missing-shared-texture-bank',8))) {
    $n = @($compRefused | Where-Object { $_.refusal_group -eq $pair[0] }).Count
    Assert-True ($n -eq $pair[1]) ('coverage-completion refusal group ' + $pair[0] + ' has ' + $n + ' rows, expected ' + $pair[1])
}
$compTotal = @($compRows | Group-Object family | ForEach-Object { $_.Name + ':' + $_.Count } | Sort-Object)
Assert-True (($compTotal -join ',') -eq 'battle-action:1011,collision:1178,event-script:736,font:25,map:667,script:1068,unknown:1111') 'coverage-completion manifest family counts do not match 1011/1178/736/25/667/1068/1111'
Assert-True ($md -match '\| map \| 667 \| 0 \|[^\r\n]*\| 657 \| 10 \| 0 \| 0 \|') 'summary Markdown map row lacks 657 yes / 10 no / 0 not_run'
Assert-True ($md -match '\| font \| 25 \| 25 \|[^\r\n]*\| 24 \| 1 \| 0 \| 0 \|') 'summary Markdown font row lacks 24 yes / 1 no / 0 not_run'
Assert-True ($md -notmatch 'Families with no converted export yet:[^\.\r\n]*`map`') 'summary Markdown still lists map as having no converted export'
Assert-True ($md -notmatch 'Families with no converted export yet:[^\.\r\n]*`font`') 'summary Markdown still lists font as having no converted export'

# Evidence list: each recorded family count points to its proof manifest and TSV in summary Sources.
$sourcePaths = @($summary.Sources | ForEach-Object { [string]$_.Path })
foreach ($rel in @('docs/workbench/export-data-table-common-format-manifest-2026-12-23.tsv', 'docs/workbench/export-data-table-common-format-proof-2026-12-23.tsv', 'docs/workbench/export-texture-member-common-format-manifest-2026-12-23.tsv', 'docs/workbench/export-texture-member-common-format-proof-2026-12-23.tsv', 'docs/workbench/export-package-common-format-manifest-2026-12-23.tsv', 'docs/workbench/export-sound-common-format-manifest-2026-12-23.tsv', 'docs/workbench/export-coverage-completion-manifest-2026-12-23.tsv', 'docs/workbench/export-coverage-completion-proof-2026-12-23.tsv', 'docs/workbench/export-partial-refusals-2026-12-23.tsv', 'docs/workbench/v1-coverage-reconciliation-2026-12-23.md')) {
    Assert-True ($sourcePaths -contains $rel) ('summary Sources is missing the proof file ' + $rel)
    Assert-True ($md.Contains($rel)) ('summary Markdown Sources table is missing the proof file ' + $rel)
}

$elapsed = [int64]((Get-Date) - $script:StartedAt).TotalMilliseconds
Write-Host ('PASS converted export definition and ledger column verified checks=' + $checks + ' rows=' + $rows + ' yes=' + $counts['yes'] + ' no=' + $counts['no'] + ' not_run=' + $counts['not_run'] + ' not_applicable=' + $counts['not_applicable'] + ' package_yes=' + $pkgYes + ' package_preview_yes=' + $pkgPreview)
