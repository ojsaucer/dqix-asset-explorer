# F-08: every refusal must name the path, what was done to it, and the reason.
#
# The five cases come from DqixRefusalCases.ps1, the same file Check-DqixKnownDefects.ps1 uses for
# D-9, so this tool and the defect driver cannot drift. Nothing is repaired by the script; the access
# rules it changes are put back in a finally block inside the shared case runner.
#
#   powershell -NoProfile -File tests/qa/Check-DqixRefusalWording.ps1 `
#     -Exe <build>\DQIXAssetExplorer.exe -Workspace <prepared ws> -Model tests\qa\synthetic\unit.nsbmd
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$Workspace,
    [string]$Model,
    [int]$BoundedSeconds = 90,
    [string]$Receipt
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([String]::IsNullOrEmpty($Model)) {
    $candidate = Join-Path $PSScriptRoot 'synthetic\unit.nsbmd'
    if (Test-Path -LiteralPath $candidate) { $Model = $candidate }
}
if ([String]::IsNullOrEmpty($Model) -or !(Test-Path -LiteralPath $Model)) { throw 'A model is required for the export refusal cases.' }
. (Join-Path $PSScriptRoot 'DqixRefusalCases.ps1')
$log = [Collections.Generic.List[string]]::new()
function Say([string]$Line) { Write-Output $Line; $log.Add($Line) }

Say "EXE: $Exe"
Say ("EXE SHA256: " + (Get-FileHash -LiteralPath $Exe -Algorithm SHA256).Hash.ToLowerInvariant())
Say "WORKSPACE: $Workspace"
Say "MODEL: $Model"
Say ''
$cases = Invoke-DqixRefusalCases -Exe ([IO.Path]::GetFullPath($Exe)) -Workspace ([IO.Path]::GetFullPath($Workspace)) -Model ([IO.Path]::GetFullPath($Model)) -Seconds $BoundedSeconds
$failed = 0
$ran = 0
foreach ($case in $cases) {
    if ($case.Skipped) {
        Say "CASE $($case.Id) $($case.Name) => SKIPPED"
        Say "  NOTE: $($case.Note)"
        continue
    }
    $ran++
    $verdict = if ($case.Pass) { 'PASS' } else { 'FAIL'; $failed++ }
    Say "CASE $($case.Id) $($case.Name) => $verdict"
    Say "  EXIT: $($case.Exit)"
    Say "  SENTENCE: $($case.Sentence)"
    Say "  EXPECTED: $($case.Expected)"
    Say ("  MATCH: " + $case.Matches + "   NAMES PATH: " + $case.PathNamed + "   NAMES ATTEMPT: " + $case.AttemptNamed + "   NAMES REASON: " + $case.ReasonNamed)
    if ($case.Note) { Say "  NOTE: $($case.Note)" }
    Say ''
}
Say ("SUMMARY: " + ($ran - $failed) + " of " + $ran + " cases meet the rule; $failed fail.")
if (![String]::IsNullOrEmpty($Receipt)) {
    $header = @("Refusal wording, $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')", '')
    [IO.File]::WriteAllLines([IO.Path]::GetFullPath($Receipt), ($header + $log), (New-Object Text.UTF8Encoding($false)))
    Say "RECEIPT: $([IO.Path]::GetFullPath($Receipt))"
}
if ($failed -gt 0) { exit 1 }
