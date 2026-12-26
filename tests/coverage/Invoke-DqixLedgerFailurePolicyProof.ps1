<# .SYNOPSIS
Regression proof for the coverage-ledger failure policy.
.DESCRIPTION
Runs Verify-DqixCoverageLedger.ps1 against three derived copies of the committed ledger:
  1. a legitimate failure resolution (failure yes -> no) passes when compared by resource ID;
  2. an unresolved operation with an empty failure_reason fails;
  3. a new failure (failure no -> yes) is caught as NEW REGRESSION even when another row resolves.
Copies are written in the test temp folder only; the repository ledger, summary and Markdown are not
modified. Needs Windows PowerShell -STA.
#>
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
Add-Type -AssemblyName Microsoft.VisualBasic
$RepoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$Workbench = Join-Path $RepoRoot 'docs\workbench'
$Ledger = Join-Path $Workbench 'coverage-ledger.csv'
$Summary = Join-Path $Workbench 'coverage-ledger-summary.json'
$Markdown = Join-Path $Workbench 'coverage-ledger-summary.md'
$Verifier = Join-Path $PSScriptRoot 'Verify-DqixCoverageLedger.ps1'
if (!$TestRoot) { $TestRoot = Join-Path $env:TEMP ('dqix-ledger-failure-policy-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)

function CsvField([string]$s) {
    if ($null -eq $s) { return '' }
    if ($s.IndexOfAny([char[]]@(',', '"', "`r", "`n")) -ge 0) { return '"' + $s.Replace('"', '""') + '"' }
    return $s
}

# Find one failure=no row that is fully resolved, and two failure=yes rows with a reason.
$parser = New-Object Microsoft.VisualBasic.FileIO.TextFieldParser($Ledger)
$col = @{}
$resolvedRid = $null; $missingRid = $null; $newBreakRid = $null
try {
    $parser.TextFieldType = [Microsoft.VisualBasic.FileIO.FieldType]::Delimited
    $parser.SetDelimiters(','); $parser.HasFieldsEnclosedInQuotes = $true; $parser.TrimWhiteSpace = $false
    $header = $parser.ReadFields()
    for ($i = 0; $i -lt $header.Count; $i++) { $col[$header[$i]] = $i }
    while (!$parser.EndOfData) {
        $f = $parser.ReadFields()
        if ($null -eq $f) { continue }
        $rid = $f[$col['resource_id']]
        if ($rid.IndexOfAny([char[]]@(',', '"')) -ge 0) { continue }
        if ($null -eq $resolvedRid -and $f[$col['failure']] -eq 'not_applicable' -and
            $f[$col['raw_export']] -eq 'yes' -and $f[$col['preview']] -eq 'yes' -and $f[$col['converted_export']] -eq 'yes') {
            $resolvedRid = $rid
        }
        if ($f[$col['failure']] -eq 'yes' -and -not [string]::IsNullOrWhiteSpace($f[$col['failure_reason']]) -and
            ($f[$col['raw_export']] -eq 'no' -or $f[$col['preview']] -eq 'no' -or $f[$col['converted_export']] -eq 'no')) {
            if ($null -eq $missingRid) { $missingRid = $rid }
            elseif ($null -eq $newBreakRid -and $rid -ne $missingRid) { $newBreakRid = $rid }
        }
        if ($null -ne $resolvedRid -and $null -ne $missingRid -and $null -ne $newBreakRid) { break }
    }
} finally { $parser.Close() }
if ($null -eq $resolvedRid -or $null -eq $missingRid -or $null -eq $newBreakRid) { throw 'Could not find the needed ledger rows for the failure-policy proof.' }

function New-ModifiedLedger([string]$source, [string]$target, [hashtable]$changesByRid) {
    $reader = New-Object IO.StreamReader($source)
    $writer = New-Object IO.StreamWriter($target, $false, (New-Object Text.UTF8Encoding($false)))
    $changed = 0
    try {
        while ($null -ne ($line = $reader.ReadLine())) {
            $c1 = $line.IndexOf(','); $c2 = if ($c1 -ge 0) { $line.IndexOf(',', $c1 + 1) } else { -1 }
            $lineRid = if ($c1 -ge 0 -and $c2 -gt $c1) { $line.Substring($c1 + 1, $c2 - $c1 - 1) } else { '' }
            if (!$changesByRid.ContainsKey($lineRid)) { $writer.WriteLine($line); continue }
            $lp = New-Object Microsoft.VisualBasic.FileIO.TextFieldParser((New-Object IO.StringReader($line)))
            try {
                $lp.TextFieldType = [Microsoft.VisualBasic.FileIO.FieldType]::Delimited
                $lp.SetDelimiters(','); $lp.HasFieldsEnclosedInQuotes = $true; $lp.TrimWhiteSpace = $false
                $f = $lp.ReadFields()
            } finally { $lp.Close() }
            $rid = $f[$col['resource_id']]
            foreach ($field in $changesByRid[$rid].Keys) { $f[$col[$field]] = [string]$changesByRid[$rid][$field] }
            $parts = New-Object 'string[]' $f.Count
            for ($i = 0; $i -lt $f.Count; $i++) { $parts[$i] = CsvField $f[$i] }
            $writer.WriteLine([string]::Join(',', $parts))
            $changed++
        }
    } finally { $reader.Close(); $writer.Close() }
    if ($changed -ne $changesByRid.Count) { throw ('Modified ledger row count ' + $changed + ' does not equal requested ' + $changesByRid.Count) }
}

$resolvedBaseline = Join-Path $run 'baseline-legit-resolution.csv'
New-ModifiedLedger $Ledger $resolvedBaseline @{ $resolvedRid = @{ failure = 'yes'; failure_reason = 'synthetic baseline failure for resolution proof' } }

$missingLedger = Join-Path $run 'current-missing-reason.csv'
New-ModifiedLedger $Ledger $missingLedger @{ $missingRid = @{ failure_reason = '' } }
$missingSummary = Join-Path $run 'summary-missing-reason.json'
$summaryObj = Get-Content -LiteralPath $Summary -Raw -Encoding UTF8 | ConvertFrom-Json
$summaryObj.Ledger.SHA256 = (Get-FileHash -LiteralPath $missingLedger -Algorithm SHA256).Hash.ToLowerInvariant()
$summaryObj.Ledger.Bytes = (Get-Item -LiteralPath $missingLedger).Length
[IO.File]::WriteAllText($missingSummary, ($summaryObj | ConvertTo-Json -Depth 100), (New-Object Text.UTF8Encoding($false)))

$mixedBaseline = Join-Path $run 'baseline-new-break-and-resolution.csv'
New-ModifiedLedger $Ledger $mixedBaseline @{
    $resolvedRid = @{ failure = 'yes'; failure_reason = 'synthetic baseline failure for resolution proof' }
    $newBreakRid = @{ failure = 'not_applicable'; failure_reason = '' }
}

function Invoke-Verifier([string[]]$extra) {
    $argv = @('-NoProfile', '-STA', '-ExecutionPolicy', 'Bypass', '-File', $Verifier, '-RepoRoot', $RepoRoot) + $extra
    $oldPreference = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $text = & powershell.exe @argv 2>&1 | Out-String
        $code = $LASTEXITCODE
    } finally { $ErrorActionPreference = $oldPreference }
    return [pscustomobject]@{ Code = $code; Text = $text }
}
function Assert([string]$Name, [bool]$Value, [string]$Detail) {
    if (!$Value) { throw ('FAIL: ' + $Name + ' :: ' + $Detail) }
    Write-Output ('PASS: ' + $Name)
}

$case1 = Invoke-Verifier @('-BaselineLedgerPath', $resolvedBaseline)
Assert 'Legitimate failure resolution by resource ID passes' ($case1.Code -eq 0 -and $case1.Text -match 'PASS failure resolutions vs baseline ledger resolved=1 new=0') (($case1.Text -split "`r?`n" | Select-Object -Last 8) -join ' | ')

$case2 = Invoke-Verifier @('-LedgerPath', $missingLedger, '-SummaryPath', $missingSummary, '-MarkdownPath', $Markdown)
Assert 'Missing reason for an unresolved operation fails' ($case2.Code -ne 0 -and $case2.Text -match 'failure=yes but failure_reason is empty') (($case2.Text -split "`r?`n" | Select-Object -Last 8) -join ' | ')

$case3 = Invoke-Verifier @('-BaselineLedgerPath', $mixedBaseline)
Assert 'New break is caught separately even when another row resolves' ($case3.Code -ne 0 -and $case3.Text -match 'Failure accounting vs baseline ledger resolved=1 new=1' -and $case3.Text -match ('NEW REGRESSION vs baseline ledger: 1 row\(s\) gained a failure, first=' + [regex]::Escape($newBreakRid))) (($case3.Text -split "`r?`n" | Select-Object -Last 8) -join ' | ')

Write-Output ('PASS: 3 ledger failure-policy checks (rows: resolved=' + $resolvedRid + ', missing_reason=' + $missingRid + ', new_break=' + $newBreakRid + ').')
try { Remove-Item -LiteralPath $run -Recurse -Force } catch { }
