<# .SYNOPSIS
Rom-free regression proof for the preview scoped-overlay conflict rule in the coverage ledger builder.
.DESCRIPTION
Extracts Resolve-PreviewScopedOverlay from ci/Build-DqixCoverageLedger.ps1 and checks that a scoped
pass cannot overwrite a row that the current completion manifest explicitly refuses, that a scoped
refusal cannot revoke a current completion pass, and that explicit completion metadata is preserved.
The old builder had no such helper and failed this proof.
#>
[CmdletBinding()]
param([string]$BuilderPath = '')
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$RepoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if ([string]::IsNullOrWhiteSpace($BuilderPath)) { $BuilderPath = Join-Path $RepoRoot 'ci\Build-DqixCoverageLedger.ps1' }
if (!(Test-Path -LiteralPath $BuilderPath -PathType Leaf)) { throw ('Builder not found: ' + $BuilderPath) }
$tokens = $null; $parseErrors = $null
$ast = [System.Management.Automation.Language.Parser]::ParseFile($BuilderPath, [ref]$tokens, [ref]$parseErrors)
if ($parseErrors.Count -gt 0) { throw ('Builder has parse errors: ' + $parseErrors[0].Message) }
$helper = $null
foreach ($fn in $ast.FindAll({ param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] }, $true)) {
    if ($fn.Name -eq 'Resolve-PreviewScopedOverlay') { $helper = $fn.Extent.Text; break }
}
if ($null -eq $helper) { throw 'FAIL: builder has no Resolve-PreviewScopedOverlay helper (old overlay overwrote completion refusals)' }
Invoke-Expression $helper
$builderText = Get-Content -LiteralPath $BuilderPath -Raw -Encoding UTF8
$script:Checks = 0
function Assert-Proof([string]$Name, [bool]$Value) {
    if (-not $Value) { throw ('FAIL: ' + $Name) }
    $script:Checks++
    Write-Host ('PASS ' + $Name)
}

$r = Resolve-PreviewScopedOverlay $true $false 'blank PNG: one flat colour covers the whole image where content is expected' $true 'fat:67!0!5'
Assert-Proof 'explicit completion refusal rejects a conflicting scoped pass' ($r.Conflict -and $r.RejectReason -match 'current completion manifest refuses this row' -and $r.FailMessage.Length -eq 0 -and !$r.UpdateRowMetadata)
$r = Resolve-PreviewScopedOverlay $true $true '' $true 'fat:100!0'
Assert-Proof 'explicit completion pass keeps its metadata on scoped pass' (!$r.Conflict -and $r.RejectReason.Length -eq 0 -and $r.FailMessage.Length -eq 0 -and !$r.UpdateRowMetadata)
$r = Resolve-PreviewScopedOverlay $true $true '' $false 'fat:100!0'
Assert-Proof 'scoped refusal of an explicit completion pass fails with the row id' (!$r.Conflict -and $r.RejectReason.Length -eq 0 -and $r.FailMessage -match 'fat:100!0' -and !$r.UpdateRowMetadata)
$r = Resolve-PreviewScopedOverlay $true $false 'named refusal' $false 'fat:67!0!5'
Assert-Proof 'matching scoped refusal of an explicit completion refusal keeps completion metadata' (!$r.Conflict -and $r.RejectReason.Length -eq 0 -and $r.FailMessage.Length -eq 0 -and !$r.UpdateRowMetadata)
$r = Resolve-PreviewScopedOverlay $false $false '' $true 'legacy-row'
Assert-Proof 'legacy completion rows still accept scoped metadata overlay' (!$r.Conflict -and $r.RejectReason.Length -eq 0 -and $r.FailMessage.Length -eq 0 -and $r.UpdateRowMetadata)
Assert-Proof 'builder loop calls the conflict helper and gates row metadata on it' ($builderText.Contains('$overlay = Resolve-PreviewScopedOverlay $completionExplicit $completionPassed $completionRefusal ($sv -eq ''pass'') $rid') -and $builderText.Contains('if ($overlay.UpdateRowMetadata)'))
Write-Host ('PASS preview overlay conflict proof checks=' + $script:Checks)
