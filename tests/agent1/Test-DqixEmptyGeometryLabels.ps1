[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
. (Join-Path $root 'scripts\CompileAll2.ps1')

$checks = 0
function Assert([bool]$condition, [string]$message) {
    if (!$condition) { throw "FAIL: $message" }
    $script:checks++
}

$evidencePath = Join-Path $root 'data\dqix-empty-geometry-label-evidence.tsv'
$monsterHashesPath = Join-Path $root 'tests\workbench\fixtures\dqix-monster-model-relation-hashes.tsv'
$catalog = [DqixEmptyGeometryLabelCatalog]::FromText([IO.File]::ReadAllText($evidencePath))
$evidence = @([IO.File]::ReadAllLines($evidencePath) | Select-Object -Skip 1 | ForEach-Object {
    $f = $_.Split("`t")
    if ($f.Length -ne 20) { throw 'Malformed empty-geometry evidence row.' }
    [pscustomobject]@{ OriginalId=$f[0]; ContextId=$f[1]; Source=$f[2]; Sha256=$f[3]; Family=$f[4]; Cause=$f[5]; Label=$f[6]; Offset=$f[7]; NodeCount=[int]$f[8]; ShapeCount=[int]$f[10]; MaterialCount=[int]$f[11]; VertexCount=[int]$f[12]; PolygonCount=[int]$f[13]; TriangleCount=[int]$f[14]; QuadCount=[int]$f[15]; ShapeDraws=[int]$f[16]; MaterialBinds=[int]$f[17]; MonsterRelationMatch=$f[19] }
})
Assert ($catalog.Count -eq 155 -and $evidence.Count -eq 155) 'All 155 verified model contexts are loaded exactly once.'
Assert (@($evidence.OriginalId | Sort-Object -Unique).Count -eq 155) 'Each model context has a unique original id.'
Assert (@($evidence.ContextId | Sort-Object -Unique).Count -eq 155) 'Each row retains the current prepared context id.'
Assert (@($evidence.Sha256 | Where-Object { $_ -notmatch '^[0-9a-f]{64}$' }).Count -eq 0) 'Each model byte identity is a SHA-256.'
Assert (@($evidence | Where-Object { !$_.Source -or !$_.Offset -or $_.Offset -notmatch '^NSBMD member \+0x[0-9A-F]+.*\+0x[0-9A-F]+.*\+0x[0-9A-F]+' }).Count -eq 0) 'Every label has a source relation path and explicit NSBMD byte offsets.'
Assert (@($evidence | Where-Object { $_.NodeCount -lt 1 -or $_.ShapeCount -ne 0 -or $_.MaterialCount -ne 0 -or $_.VertexCount -ne 0 -or $_.PolygonCount -ne 0 -or $_.TriangleCount -ne 0 -or $_.QuadCount -ne 0 -or $_.ShapeDraws -ne 0 -or $_.MaterialBinds -ne 0 }).Count -eq 0) 'Every cause is supported by the recorded node-only, zero-geometry facts.'

$expectedCauses = @{ 'camera-rig'=88; 'effect-anchor'=56; 'attachment-anchor'=7; 'purpose-unavailable'=4 }
foreach ($cause in $expectedCauses.Keys) {
    Assert (@($evidence | Where-Object Cause -eq $cause).Count -eq $expectedCauses[$cause]) "The $cause label kind has its verified count."
}
Assert (@($evidence | Where-Object { $_.Cause -eq 'purpose-unavailable' -and $_.Label -match 'unavailable' }).Count -eq 4) 'Unproven runtime purpose is explicitly labeled unavailable.'
Assert (@($evidence | Where-Object { $_.Cause -eq 'camera-rig' -and $_.Label -eq 'Node-only rig (camera)' }).Count -eq 88) 'Camera rigs use the approved plain label.'
Assert (@($evidence | Where-Object { $_.Cause -eq 'effect-anchor' -and $_.Label -eq 'Node-only rig (effect anchor)' }).Count -eq 56) 'Effect-family anchor rigs use their structural label.'
Assert (@($evidence | Where-Object { $_.Cause -eq 'attachment-anchor' -and $_.Label -eq 'Node-only rig (attachment anchor)' }).Count -eq 7) 'Attachment anchor rigs use their structural label.'

$expectedFamilies = @{ chara=37; chara_sub=1; effect=56; enemy=5; event_lv5=32; map=21; pack_lv5=3 }
foreach ($family in $expectedFamilies.Keys) {
    Assert (@($evidence | Where-Object Family -eq $family).Count -eq $expectedFamilies[$family]) "The $family family count is verified."
}

$monsterRelationRows = @([IO.File]::ReadAllLines($monsterHashesPath) | Where-Object { ![string]::IsNullOrWhiteSpace($_) } | ForEach-Object {
    $f = $_.Split("`t"); if ($f.Length -ne 2) { throw 'Malformed Monster relation hash fixture.' }
    [pscustomobject]@{ EntityId=$f[0]; Sha256=$f[1] }
})
Assert ($monsterRelationRows.Count -eq 438) 'All 438 verified Monster model relations are represented in the ROM-free fixture.'
$monsterSha = @{}; foreach ($relation in $monsterRelationRows) { $monsterSha[$relation.Sha256.ToLowerInvariant()] = $true }
$overlap = @($evidence | Where-Object { $monsterSha.ContainsKey($_.Sha256.ToLowerInvariant()) })
Assert ($overlap.Count -eq 0 -and @($evidence | Where-Object MonsterRelationMatch -ne 'False').Count -eq 0) 'None of the 155 labels can resolve to a verified Monster model relation.'

$sample = $evidence[0]
$mapped = $catalog.Find($sample.OriginalId, $sample.Source, $sample.Sha256)
Assert ($null -ne $mapped -and $mapped.Label -ceq $sample.Label) 'The shared catalog returns the exact row label for an exact model identity.'
Assert ($mapped.Tooltip.StartsWith($mapped.Label + '. Source: ' + $mapped.Source + '. Byte offset: ' + $mapped.Offset, [StringComparison]::Ordinal)) 'Tooltip wording comes from the same label, source and offset evidence as the row.'
$context = [DqixModelContext]::new(); $context.OriginalId=$sample.OriginalId; $context.Source=$sample.Source; $context.SourceSHA256=$sample.Sha256
$descriptor = [DqixBrowserItemDescriptor]::new()
Assert ($catalog.ApplyTo($context, $descriptor)) 'Verified model context applies its shared label descriptor.'
Assert ($descriptor.Subtitle -ceq $mapped.Label -and $descriptor.UnavailableReason -ceq $mapped.Tooltip -and $descriptor.State -eq [DqixBrowserItemState]::Unavailable) 'Visible row label and tooltip are populated from the same evidence object.'
Assert ($descriptor.UnavailableReason.Contains($sample.Source) -and $descriptor.UnavailableReason.Contains($sample.Offset)) 'The row tooltip carries the source path and byte offset.'
Assert ($null -eq $catalog.Find($sample.OriginalId, $sample.Source, ('0' * 64))) 'A model with a different byte identity receives no label.'
Assert ($null -eq $catalog.Find($sample.OriginalId, $sample.Source + '.other', $sample.Sha256)) 'A model with a different source relation receives no label.'
Assert (!$catalog.ApplyTo([DqixModelContext]::new(), [DqixBrowserItemDescriptor]::new())) 'A Monster-style row without an exact model-context identity remains unchanged.'
Assert ($null -eq $catalog.Find('unknown-context', 'data/unknown.nsbmd', ('a' * 64))) 'An unknown context remains unlabelled instead of borrowing a nearby cause.'

Write-Output ("PASS: $checks ROM-free empty-geometry label evidence and exact-key lookup checks; 155 labels, 438 Monster relation hashes, 0 overlaps.")
