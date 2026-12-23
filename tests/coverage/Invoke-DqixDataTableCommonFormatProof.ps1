<# .SYNOPSIS
Real-ROM proof run for the 60 open data-table rows (CSV and JSON exports plus named refusals).

.DESCRIPTION
Reads the ledger `docs/workbench/coverage-ledger.csv` for data-table rows whose
`converted_export_common_format` is not `yes` (the 60 open rows), loads each decoded member
from the accepted workspace (`UNPACKED/data/data/...`), runs the production
`DqixNatPreviewPanel` reader/export path, and opens every exported CSV in Microsoft Excel
(COM, read-only) and checks every CSV/JSON with Python's standard csv and json readers.
Refused rows must write no CSV/JSON and keep their exact ROM-measured reason.

Writes the per-row manifest (-ManifestPath), the per-family proof summary (-ProofPath), and
keeps outputs in a temporary audit folder. No ROM-derived asset is written into the repository
except the metadata manifests. Needs Windows PowerShell -STA, Microsoft Excel and Python 3 (py -3).
#>
[CmdletBinding()]
param(
    [string]$Workspace = 'C:/Users/johnn/Desktop/v1-acceptance/ws-a2/a5bbe96f69256d97/b-0cf8eb52468f',
    [string]$LedgerPath = '',
    [string]$ManifestPath = '',
    [string]$ProofPath = '',
    [string]$AuditDir = ''
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this proof script with Windows PowerShell -STA.' }
$RepoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if ([string]::IsNullOrWhiteSpace($LedgerPath)) { $LedgerPath = Join-Path $RepoRoot 'docs\workbench\coverage-ledger.csv' }
if ([string]::IsNullOrWhiteSpace($ManifestPath)) { $ManifestPath = Join-Path $RepoRoot 'docs\workbench\export-data-table-common-format-manifest-2026-12-23.tsv' }
if ([string]::IsNullOrWhiteSpace($ProofPath)) { $ProofPath = Join-Path $RepoRoot 'docs\workbench\export-data-table-common-format-proof-2026-12-23.tsv' }
if ([string]::IsNullOrWhiteSpace($AuditDir)) { $AuditDir = Join-Path $env:TEMP ('dqix-datatable-common-proof-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)) }
$unpacked = Join-Path $Workspace 'UNPACKED'
if (!(Test-Path -LiteralPath (Join-Path $unpacked 'data\data\prm\mon_btldata.nat') -PathType Leaf)) { throw "Accepted workspace UNPACKED ROM not found under $unpacked" }
if (!(Test-Path -LiteralPath $LedgerPath -PathType Leaf)) { throw "Ledger not found: $LedgerPath" }
$verifier = Join-Path $PSScriptRoot 'Verify-DqixDataTableCommonFormatOutputs.py'
if (!(Test-Path -LiteralPath $verifier -PathType Leaf)) { throw "Independent verifier not found: $verifier" }
if ($null -eq ('DqixNatPreview' -as [type]) -or $null -eq ('DqixNatPreviewPanel' -as [type])) {
    Push-Location $RepoRoot
    try { . (Join-Path $RepoRoot 'scripts\CompileAll2.ps1') } finally { Pop-Location }
}

$audit = [IO.Path]::GetFullPath($AuditDir)
if (Test-Path -LiteralPath $audit) { Remove-Item -LiteralPath $audit -Recurse -Force }
$csvDir = Join-Path $audit 'csv'; $jsonDir = Join-Path $audit 'json'
foreach ($dir in @($audit, $csvDir, $jsonDir)) { [void][IO.Directory]::CreateDirectory($dir) }

function Get-FileSha256([string]$Path) {
    $sha = [Security.Cryptography.SHA256]::Create()
    $stream = [IO.File]::OpenRead($Path)
    try { return ([BitConverter]::ToString($sha.ComputeHash($stream))).Replace('-', '').ToLowerInvariant() }
    finally { $stream.Dispose(); $sha.Dispose() }
}
function Clean([object]$Value) {
    if ($null -eq $Value) { return '' }
    return ([string]$Value).Replace("`t", ' ').Replace("`r", ' ').Replace("`n", ' ').Trim()
}
function Write-Tsv([string]$Path, [string[]]$Header, [System.Collections.Generic.List[string[]]]$Rows) {
    $text = New-Object System.Text.StringBuilder
    [void]$text.AppendLine(($Header -join "`t"))
    foreach ($row in $Rows) {
        $cells = New-Object string[] $Header.Count
        for ($i = 0; $i -lt $Header.Count; $i++) { $cells[$i] = if ($i -lt $row.Length) { Clean $row[$i] } else { '' } }
        [void]$text.AppendLine(($cells -join "`t"))
    }
    [IO.File]::WriteAllText($Path, $text.ToString(), (New-Object System.Text.UTF8Encoding($false)))
}
function SafeName([string]$Name) {
    $stem = [IO.Path]::GetFileNameWithoutExtension($Name)
    $sb = New-Object System.Text.StringBuilder
    foreach ($ch in $stem.ToCharArray()) {
        if (($ch -ge 'a' -and $ch -le 'z') -or ($ch -ge 'A' -and $ch -le 'Z') -or ($ch -ge '0' -and $ch -le '9')) { [void]$sb.Append($ch) }
        else { [void]$sb.Append('-') }
    }
    return $sb.ToString()
}

# ---------------------------------------------------------------- read the 60 open ledger rows
Add-Type -AssemblyName Microsoft.VisualBasic
$open = New-Object 'System.Collections.Generic.List[object]'
$parser = New-Object Microsoft.VisualBasic.FileIO.TextFieldParser($LedgerPath)
$parser.TextFieldType = [Microsoft.VisualBasic.FileIO.FieldType]::Delimited
$parser.SetDelimiters(','); $parser.HasFieldsEnclosedInQuotes = $true; $parser.TrimWhiteSpace = $false
try {
    $header = $parser.ReadFields()
    $ci = @{}; for ($i = 0; $i -lt $header.Length; $i++) { $ci[$header[$i]] = $i }
    while (!$parser.EndOfData) {
        $f = $parser.ReadFields()
        if ($null -eq $f) { continue }
        if ($f[$ci['family']] -ne 'data-table') { continue }
        if ($f[$ci['converted_export_common_format']] -eq 'yes') { continue }
        $open.Add([pscustomobject]@{
            ResourceId = $f[$ci['resource_id']]; OriginalPath = $f[$ci['original_path']]
            ContentSha256 = $f[$ci['content_sha256']].ToLowerInvariant(); SizeBytes = [int64]$f[$ci['size_bytes']]
        })
    }
} finally { $parser.Close() }
$open = @($open | Sort-Object OriginalPath)
Write-Host ("open data-table ledger rows: " + $open.Count)
if ($open.Count -ne 60) { throw ("expected 60 open data-table rows, got " + $open.Count) }

# ---------------------------------------------------------------- export or refuse each row
$panel = New-Object DqixNatPreviewPanel
$planEntries = New-Object 'System.Collections.Generic.List[object]'
$number = 0
$passCount = 0; $refuseCount = 0
foreach ($row in $open) {
    $number++
    $id = 'dt-{0:D3}' -f $number
    $path = [string]$row.OriginalPath
    $bang = $path.IndexOf('!')
    if ($bang -ge 0) {
        $archivePath = Join-Path $unpacked ($path.Substring(0, $bang).Replace('/', '\'))
        $member = $path.Substring($bang + 1)
    } else {
        $archivePath = Join-Path $unpacked ($path.Replace('/', '\'))
        $member = [IO.Path]::GetFileName($archivePath)
    }
    $preview = $panel.ShowMember($archivePath, $member)
    $sourceSha = $preview.SourceSHA256.ToLowerInvariant()
    $shaMatch = ($sourceSha -eq $row.ContentSha256)
    if (!$shaMatch) { throw ("source SHA-256 differs from ledger for " + $path + ": " + $sourceSha + " vs " + $row.ContentSha256) }
    $status = if ($preview.Status -eq 'ok') { 'pass' } else { 'refused' }
    $entry = [ordered]@{
        id = $id; resource_id = $row.ResourceId; original_path = $path; member = $member
        family = $preview.Family; status = $status; reason = $preview.Reason
        rows = $preview.Rows.Count; columns = $preview.Columns.Count
        column_names = @($preview.Columns.ToArray()); source_sha256 = $sourceSha; source_bytes = $preview.DecodedLength
        ledger_sha256 = $row.ContentSha256; csv = ''; json = ''
    }
    if ($preview.Status -eq 'ok') {
        $stem = $id + '-' + (SafeName $member)
        $csv = Join-Path $csvDir ($stem + '.csv')
        $json = Join-Path $jsonDir ($stem + '.json')
        [void]$panel.ExportCsvTo($csv)
        [void]$panel.ExportJsonTo($json)
        $entry.csv = $csv; $entry.json = $json
        $passCount++
        Write-Host ("PASS {0} {1} rows={2} cols={3}" -f $id, $path, $preview.Rows.Count, $preview.Columns.Count)
    } else {
        $refuseCount++
        Write-Host ("REFUSED {0} {1} reason={2}" -f $id, $path, $preview.Reason)
    }
    $planEntries.Add([pscustomobject]$entry)
}
$panel.Dispose()
if ($passCount -ne 46 -or $refuseCount -ne 14) { throw ("expected 46 export rows and 14 named refusals, got " + $passCount + " and " + $refuseCount) }

# ---------------------------------------------------------------- independent Python csv/json verification
$planPath = Join-Path $audit 'plan.json'
$resultPath = Join-Path $audit 'result.json'
$planDoc = [ordered]@{ workspace = $Workspace; ledger = $LedgerPath; entries = @($planEntries.ToArray()) }
[IO.File]::WriteAllText($planPath, ($planDoc | ConvertTo-Json -Depth 8), (New-Object System.Text.UTF8Encoding($false)))
& py @('-3', $verifier, '--plan', $planPath, '--result', $resultPath)
$pyCode = $LASTEXITCODE
if ($pyCode -ne 0) {
    $detail = if (Test-Path -LiteralPath $resultPath) { [IO.File]::ReadAllText($resultPath) } else { 'no result file' }
    throw ("independent verifier failed (exit " + $pyCode + "): " + $detail)
}
$verified = [IO.File]::ReadAllText($resultPath) | ConvertFrom-Json
if (-not $verified.ok) { throw 'independent verifier reported failures' }

# ---------------------------------------------------------------- third-party editor check: Microsoft Excel
$excel = New-Object -ComObject Excel.Application
$excel.Visible = $false
$excel.DisplayAlerts = $false
$excelVersion = [string]$excel.Version
$excelRows = @{}
$excelErrors = New-Object 'System.Collections.Generic.List[string]'
try {
    foreach ($entry in $planEntries) {
        if ($entry.status -ne 'pass') { continue }
        $info = $verified.files.PSObject.Properties[$entry.id].Value
        $book = $null
        try {
            $book = $excel.Workbooks.Open($entry.csv, 0, $true)
            $sheet = $book.Worksheets.Item(1)
            $used = $sheet.UsedRange
            $erows = [int]$used.Rows.Count
            $ecols = [int]$used.Columns.Count
            $a1 = [string]$sheet.Cells.Item(1, 1).Text
            $b2 = [string]$sheet.Cells.Item(2, 2).Text
            $expectRows = [int]$entry.rows + 1
            $expectCols = [int]$entry.columns
            if ($erows -ne $expectRows -or $ecols -ne $expectCols) {
                $excelErrors.Add(($entry.original_path + ': Excel UsedRange ' + $erows + 'x' + $ecols + ', expected ' + $expectRows + 'x' + $expectCols))
            } elseif ($a1 -ne [string]$entry.column_names[0]) {
                $excelErrors.Add(($entry.original_path + ': Excel A1 is "' + $a1 + '", expected "' + $entry.column_names[0] + '"'))
            } elseif ($b2 -ne [string]$info.sample_cell) {
                $excelErrors.Add(($entry.original_path + ': Excel B2 is "' + $b2 + '", expected "' + $info.sample_cell + '"'))
            }
            $excelRows[$entry.id] = @{ rows = $erows; cols = $ecols; a1 = $a1; b2 = $b2; check = if ($erows -eq $expectRows -and $ecols -eq $expectCols -and $a1 -eq [string]$entry.column_names[0] -and $b2 -eq [string]$info.sample_cell) { 'pass' } else { 'fail' } }
        } catch {
            $excelErrors.Add(($entry.original_path + ': Excel open failed: ' + $_.Exception.Message))
        } finally {
            if ($null -ne $book) { try { $book.Close($false) } catch { } }
        }
    }
} finally {
    try { $excel.Quit() } catch { }
    try { [void][Runtime.InteropServices.Marshal]::ReleaseComObject($excel) } catch { }
    [GC]::Collect(); [GC]::WaitForPendingFinalizers()
}
if ($excelErrors.Count -gt 0) {
    $first = ($excelErrors | Select-Object -First 10) -join '; '
    throw ("Excel verification failed (" + $excelErrors.Count + "): " + $first)
}
Write-Host ("Excel " + $excelVersion + " opened and checked " + $excelRows.Count + " CSV file(s)")

# ---------------------------------------------------------------- per-row manifest
$manifestHeader = @('resource_id','family','original_path','member','status','rows','columns','source_sha256','source_bytes','ledger_sha256_match','csv_bytes','csv_sha256','json_bytes','json_sha256','excel_check','python_check','reason','note')
$rowsOut = New-Object 'System.Collections.Generic.List[string[]]'
foreach ($entry in $planEntries) {
    $info = $verified.files.PSObject.Properties[$entry.id].Value
    if ($entry.status -eq 'pass') {
        $ex = $excelRows[$entry.id]
        $rowsOut.Add([string[]]@(
            $entry.resource_id, $entry.family, $entry.original_path, $entry.member, 'pass', [string]$entry.rows, [string]$entry.columns,
            $entry.source_sha256, [string]$entry.source_bytes, 'yes'
            [string]$info.csv_bytes, $info.csv_sha256, [string]$info.json_bytes, $info.json_sha256,
            ('pass (Excel ' + $excelVersion + ' UsedRange ' + $ex.rows + 'x' + $ex.cols + ', A1=' + $ex.a1 + ', B2=' + $ex.b2 + ')'),
            ('pass (Python ' + $verified.python_version + ' csv+json match the reader columns and rows)'),
            '', ('CSV + JSON export from DqixNatPreviewPanel; layout: ' + $entry.family + '; ' + $entry.rows + ' row(s), ' + $entry.columns + ' column(s); source SHA-256 matches the ledger')))
    } else {
        $rowsOut.Add([string[]]@(
            $entry.resource_id, $entry.family, $entry.original_path, $entry.member, 'refused', '0', '0',
            $entry.source_sha256, [string]$entry.source_bytes, 'yes', '', '', '', '', 'n/a', 'n/a (no CSV/JSON written)',
            $entry.reason, 'named refusal from the ROM reader; exact reason recorded; no layout invented'))
    }
}
Write-Tsv $ManifestPath $manifestHeader $rowsOut

# ---------------------------------------------------------------- per-family proof summary
$proofHeader = @('family','open_rows','export_pass','refused','target_format','third_party_program','csv_files_opened_in_excel','excel_check','python_csv_json_check','note')
$proofRows = New-Object 'System.Collections.Generic.List[string[]]'
$families = @($planEntries | Group-Object family | Sort-Object Name)
foreach ($group in $families) {
    $rowsIn = @($group.Group)
    $passIn = @($rowsIn | Where-Object { $_.status -eq 'pass' })
    $refusedIn = @($rowsIn | Where-Object { $_.status -ne 'pass' })
    if ($passIn.Count -gt 0) {
        $proofRows.Add([string[]]@(
            $group.Name, [string]$rowsIn.Count, [string]$passIn.Count, [string]$refusedIn.Count, 'CSV + JSON',
            ('Microsoft Excel ' + $excelVersion + ' (CSV); Python ' + $verified.python_version + ' csv+json'),
            [string]$passIn.Count, 'PASS', 'PASS',
            (($passIn | ForEach-Object { $_.member + ': ' + $_.rows + ' row(s), ' + $_.columns + ' col(s)' }) -join '; ')))
    } else {
        $reason = [string]$refusedIn[0].reason
        $proofRows.Add([string[]]@(
            $group.Name, [string]$rowsIn.Count, '0', [string]$refusedIn.Count, 'none (named refusal)', 'not applicable', '0', 'n/a', 'n/a', $reason))
    }
}
$proofRows.Add([string[]]@('TOTAL', [string]$planEntries.Count, [string]$passCount, [string]$refuseCount, 'CSV + JSON for parsed rows; none for refusals',
    ('Microsoft Excel ' + $excelVersion + ' (CSV); Python ' + $verified.python_version + ' csv+json'), [string]$passCount, 'PASS', 'PASS',
    '60 open rows: 46 exported and verified, 14 named refusals with exact ROM reasons'))
Write-Tsv $ProofPath $proofHeader $proofRows

Write-Host ("PASS: data-table common-format proof: {0} exported (CSV+JSON verified in Excel {1} and Python {2}), {3} named refusals" -f $passCount, $excelVersion, $verified.python_version, $refuseCount)
Write-Host ("Manifest: " + $ManifestPath)
Write-Host ("Proof: " + $ProofPath)
Write-Host ("Audit folder: " + $audit)
