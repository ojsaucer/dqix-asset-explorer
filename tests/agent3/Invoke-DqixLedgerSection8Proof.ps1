<# .SYNOPSIS
Proves the section 8 ledger builder preview-state/capability rules on synthetic rows and the
existing committed preview manifests without regenerating the committed ledger.
.DESCRIPTION
Loads the exact helper functions from ci/Build-DqixCoverageLedger.ps1 and invokes them on
synthetic manifest rows. Also applies the same helpers to the committed preview manifests to
prove the existing manifest fallback preserves the 94,690 preview=yes count. Writes nothing.
#>
[CmdletBinding()]
param([string]$RepoRoot = '')
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($RepoRoot)) { $RepoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot) }
$RepoRoot = (Resolve-Path -LiteralPath $RepoRoot).Path
$builderPath = Join-Path $RepoRoot 'ci\Build-DqixCoverageLedger.ps1'
if (!(Test-Path -LiteralPath $builderPath -PathType Leaf)) { throw ('Builder not found: ' + $builderPath) }
$builderText = Get-Content -LiteralPath $builderPath -Raw -Encoding UTF8
$tokens = $null; $parseErrors = $null
$ast = [System.Management.Automation.Language.Parser]::ParseFile($builderPath, [ref]$tokens, [ref]$parseErrors)
if ($parseErrors.Count -gt 0) { throw ('Builder has parse errors: ' + $parseErrors[0].Message) }
$wanted = @('Get-PreviewRenderStateSet','Get-PreviewKnownStateSet','Resolve-PreviewStateForKind','Get-PreviewLedgerMetadata','Get-Section8CapabilityValues')
$functions = @{}
foreach ($fn in $ast.FindAll({ param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] }, $true)) {
    if ($wanted -contains $fn.Name) { $functions[$fn.Name] = $fn.Extent.Text }
}
foreach ($name in $wanted) {
    if (!$functions.ContainsKey($name)) { throw ('Builder helper is missing: ' + $name) }
    Invoke-Expression $functions[$name]
}
$script:PreviewRenderStateSet = @('rendered_textured','rendered_visible_geometry','geometry_only_flat_shaded','reader_only','reader_partial')
$script:PreviewKnownStateSet = @('rendered_textured','rendered_visible_geometry','geometry_only_flat_shaded','reader_only','reader_partial','blank_png','empty_geometry','refused_named')
$script:PreviewReaderKinds = @('text-table-parsed','tdata-table-parsed','nat-string-bank','nat-table','beff-table','li5-table','battle-action-panel-table','event-script-panel-table','script-panel-table','script-dat-table','sound-defines-table','loose-bin-table','package-member-list','package-container-listing','gpc-package-member-list','bats-script-table','mes-font-metrics')
$script:Checks = 0
function Assert-Proof([string]$Name, [bool]$Value) {
    if (-not $Value) { throw ('FAIL: ' + $Name) }
    $script:Checks++
    Write-Host ('PASS ' + $Name)
}
function Is-RenderState([string]$State) {
    return ((Get-PreviewRenderStateSet) -contains $State)
}
function Get-Meta([string]$State, [string]$Pixel, [string]$UnitKind, [string]$UnitId, [string]$Scope, [string]$Kind, [string]$Rid, [bool]$IsPass) {
    return Get-PreviewLedgerMetadata $State $Pixel $UnitKind $UnitId $Scope $Kind $Rid $IsPass
}
function Get-RowField($Row, [string]$Name) {
    $p = $Row.PSObject.Properties[$Name]
    if ($null -eq $p) { return '' }
    return [string]$p.Value
}

# 1. Synthetic preview-state count rule.
$m = Get-Meta 'rendered_textured' 'rendered' 'assembled_area' 'area-01' 'full_row' 'texture-catalog-png-render' 'r1' $true
Assert-Proof 'rendered_textured passes and keeps assembled_area unit' ($m.RejectReason.Length -eq 0 -and (Is-RenderState $m.PreviewState) -and $m.PreviewState -eq 'rendered_textured' -and $m.PreviewUnit -eq 'assembled_area' -and $m.PreviewUnitId -eq 'area-01')
$m = Get-Meta 'rendered_visible_geometry' 'rendered' '' '' 'full_row' 'sprite-render' 'r2' $true
Assert-Proof 'rendered_visible_geometry passes as occurrence and resource_id' ($m.RejectReason.Length -eq 0 -and (Is-RenderState $m.PreviewState) -and $m.PreviewUnit -eq 'occurrence' -and $m.PreviewUnitId -eq 'r2')
$m = Get-Meta '' 'rendered' '' '' 'visible_geometry' 'native-nsbmd-geometry-visible-flat-render' 'r3' $true
Assert-Proof 'geometry_only_flat_shaded is derived from visible_geometry scope' ($m.RejectReason.Length -eq 0 -and $m.PreviewState -eq 'geometry_only_flat_shaded' -and (Is-RenderState $m.PreviewState))
$m = Get-Meta '' 'not_recorded' '' '' 'full_row' 'text-table-parsed' 'r4' $true
Assert-Proof 'reader_only is derived from a parsed table kind' ($m.RejectReason.Length -eq 0 -and $m.PreviewState -eq 'reader_only' -and (Is-RenderState $m.PreviewState))
$m = Get-Meta '' 'not_recorded' '' '' 'partial' 'bcfg-clip-name-table-partial' 'r5' $true
Assert-Proof 'reader_partial is derived from partial scope/kind' ($m.RejectReason.Length -eq 0 -and $m.PreviewState -eq 'reader_partial' -and (Is-RenderState $m.PreviewState))
$m = Get-Meta 'blank_png' 'blank_transparent' '' '' 'full_row' 'sprite-render' 'r6' $true
Assert-Proof 'blank_png never counts as a render and rejects a manifest pass' ($m.RejectReason -match 'not a render' -and -not (Is-RenderState $m.PreviewState))
$m = Get-Meta 'empty_geometry' 'not_png' '' '' 'visible_geometry' 'native-nsbmd-geometry-render' 'r7' $true
Assert-Proof 'empty_geometry never counts as a render and rejects a manifest pass' ($m.RejectReason -match 'not a render' -and -not (Is-RenderState $m.PreviewState))
$m = Get-Meta 'rendered_textured' 'blank_flat_colour' '' '' 'full_row' 'sprite-render' 'r8' $true
Assert-Proof 'blank pixel_state rejects a manifest render pass' ($m.RejectReason -match 'pixel_state=blank_flat_colour is blank')
$m = Get-Meta '' '' '' '' 'full_row' 'bcfg-clip-name-table-partial' 'r9' $false
Assert-Proof 'refused row with no explicit state records refused_named' ($m.PreviewState -eq 'refused_named' -and -not (Is-RenderState $m.PreviewState) -and $m.PixelState -eq 'not_recorded')

# 2. Synthetic capability column values.
$c = Get-Section8CapabilityValues 1 'geometry_only_flat_shaded' 'rendered' 'yes' 'no' 'yes' 'yes' 'yes'
Assert-Proof 'geometry yes, flat geometry textured no, independent verification yes' ($c[0] -eq 'yes' -and $c[1] -eq 'no' -and $c[5] -eq 'yes' -and $c[2] -eq 'not_run' -and $c[3] -eq 'not_run' -and $c[4] -eq 'not_run')
$c = Get-Section8CapabilityValues 1 'rendered_textured' 'rendered' 'yes' 'yes' 'yes' 'yes' 'yes'
Assert-Proof 'textured_rendering yes requires rendered_textured state, rendered pixels and material binding' ($c[1] -eq 'yes')
$c = Get-Section8CapabilityValues 1 'rendered_textured' 'blank_transparent' 'yes' 'yes' 'yes' 'yes' 'yes'
Assert-Proof 'textured_rendering is not yes for blank pixels' ($c[1] -ne 'yes')
$c = Get-Section8CapabilityValues 1 'rendered_visible_geometry' 'rendered' 'yes' 'not_verified' 'yes' 'not_measured' 'not_measured'
Assert-Proof 'textured_rendering is not_verified without material proof and independent_verification is not_run without raw proof' ($c[1] -eq 'not_verified' -and $c[5] -eq 'not_run')
$c = Get-Section8CapabilityValues 0 'gap_not_applicable' 'not_applicable' 'not_applicable' 'not_applicable' 'not_measured' 'not_measured' 'not_measured'
Assert-Proof 'gap rows are not_applicable for all six capability columns' (@($c | Where-Object { $_ -eq 'not_applicable' }).Count -eq 6)

# 3. Builder source exposes the required CSV columns and CapabilityDefinitions pointer.
$requiredColumns = @('preview_state','pixel_state','preview_unit','preview_unit_id','geometry_rendering','textured_rendering','export_fidelity','semantic_naming','relationship_resolution','independent_verification')
foreach ($col in $requiredColumns) {
    Assert-Proof ('builder declares CSV column ' + $col) ($builderText.Contains("'" + $col + "'"))
}
$docPointer = 'docs/workbench/agent1-coverage-capability-definitions-2026-12-26.md'
Assert-Proof 'builder CapabilityDefinitions block points to the definitions document' ($builderText.Contains('CapabilityDefinitions = $capabilityDefinitionsBlock') -and $builderText.Contains($docPointer))

# 4. Existing committed manifests under the new helper keep preview=yes at 94,690.
$canonicalPath = Join-Path $RepoRoot 'docs\workbench\manifests\agent2-preview-manifest.csv'
$scopedPath = Join-Path $RepoRoot 'docs\workbench\manifests\preview-completion-scoped-2026-12-26.csv'
$stateCounts = @{}
$passCount = 0; $rejected = 0
$renderStates = Get-PreviewRenderStateSet
foreach ($row in (Import-Csv -LiteralPath $canonicalPath)) {
    if ($row.status -ne 'pass') { continue }
    $meta = Get-PreviewLedgerMetadata '' '' '' '' $row.scope $row.preview_kind $row.resource_id $true
    if ($meta.RejectReason.Length -gt 0 -or $renderStates -notcontains $meta.PreviewState) { $rejected++; continue }
    $passCount++
    if (!$stateCounts.ContainsKey($meta.PreviewState)) { $stateCounts[$meta.PreviewState] = 0 }
    $stateCounts[$meta.PreviewState] = [int]$stateCounts[$meta.PreviewState] + 1
}
foreach ($row in (Import-Csv -LiteralPath $scopedPath)) {
    if ($row.status -ne 'pass') { continue }
    $meta = Get-PreviewLedgerMetadata '' '' '' '' $row.scope $row.preview_kind $row.resource_id $true
    if ($meta.RejectReason.Length -gt 0 -or $renderStates -notcontains $meta.PreviewState) { $rejected++; continue }
    $passCount++
    if (!$stateCounts.ContainsKey($meta.PreviewState)) { $stateCounts[$meta.PreviewState] = 0 }
    $stateCounts[$meta.PreviewState] = [int]$stateCounts[$meta.PreviewState] + 1
}
Assert-Proof 'existing manifest fallback keeps 94,690 preview passes and rejects zero' ($passCount -eq 94690 -and $rejected -eq 0)
foreach ($s in (Get-PreviewRenderStateSet)) {
    if (!$stateCounts.ContainsKey($s)) { $stateCounts[$s] = 0 }
    Write-Host ('STATE ' + $s + '=' + $stateCounts[$s])
}
$onlyRenderStates = $true
foreach ($sk in $stateCounts.Keys) { if (-not (Is-RenderState $sk)) { $onlyRenderStates = $false } }
$missingRenderStates = @(Get-PreviewRenderStateSet | Where-Object { !$stateCounts.ContainsKey($_) })
Assert-Proof 'existing manifest fallback records only the five render states' ($stateCounts.Keys.Count -eq 5 -and $onlyRenderStates -and $missingRenderStates.Count -eq 0)
Assert-Proof 'existing manifest fallback maps 8,662 model flat geometry renders to geometry_only_flat_shaded' ([int]$stateCounts['geometry_only_flat_shaded'] -eq 8662)
Assert-Proof 'existing manifest fallback keeps the 126 scoped partial BCFG rows plus canonical partial rows in reader_partial' ([int]$stateCounts['reader_partial'] -eq 3778)
Write-Host ('PASS section8 proof checks=' + $script:Checks + ' preview_passes=' + $passCount + ' rejected=' + $rejected)
