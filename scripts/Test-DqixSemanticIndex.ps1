<#
.SYNOPSIS
Targeted check of the v1 semantic index generator and output contract.

.DESCRIPTION
Runs in Windows PowerShell 5.1. With no -ExistingOnly, builds into a temporary directory outside the
workspace, validates the contract and real monster coverage, runs the generator again to prove the
incremental unchanged path, then removes the temporary directory. With -ExistingOnly, validates an
already generated index directory (default <Workspace>\SEMANTIC_INDEX).
#>
[CmdletBinding()]
param(
    [string]$Workspace = '',
    [string]$InventoryPath = '',
    [string]$IndexDir = '',
    [switch]$ExistingOnly
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$script = Join-Path $repo 'scripts\Build-DqixSemanticIndex.ps1'
function Assert([bool]$condition, [string]$message) { if (-not $condition) { throw "FAIL: $message" } }
function Sha256File([string]$path) {
    $sha = [Security.Cryptography.SHA256]::Create()
    $stream = [IO.File]::OpenRead($path)
    try { return ([BitConverter]::ToString($sha.ComputeHash($stream)) -replace '-', '').ToLowerInvariant() }
    finally { $stream.Dispose(); $sha.Dispose() }
}
function Check-Index([string]$dir, [string]$workspace, [bool]$expectState) {
    $indexPath = Join-Path $dir 'semantic-index.json'
    $manifestPath = Join-Path $dir 'semantic-index.manifest.json'
    Assert (Test-Path -LiteralPath $indexPath -PathType Leaf) "index exists: $indexPath"
    Assert (Test-Path -LiteralPath $manifestPath -PathType Leaf) "manifest exists: $manifestPath"
    $cp = Get-Content -LiteralPath (Join-Path $workspace 'checkpoint\viewer-checkpoint.json') -Raw | ConvertFrom-Json
    $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    $index = Get-Content -LiteralPath $indexPath -Raw | ConvertFrom-Json
    Assert ($manifest.Kind -eq 'dqix-semantic-index-manifest') 'manifest Kind'
    Assert ($manifest.SchemaVersion -eq 1) 'manifest SchemaVersion'
    Assert ($manifest.Status -eq 'complete') 'manifest Status complete'
    Assert ($manifest.RomSHA256 -eq $cp.RomSHA256) 'manifest RomSHA256 matches checkpoint'
    Assert ($manifest.Output.SHA256 -eq (Sha256File $indexPath)) 'manifest output sha256 matches index file'
    Assert ([int]$manifest.Output.Bytes -eq (Get-Item -LiteralPath $indexPath).Length) 'manifest output byte count'
    foreach ($ev in $manifest.Evidence) {
        $p = Join-Path $dir ($ev.Path -replace '/', '\')
        Assert (Test-Path -LiteralPath $p -PathType Leaf) "evidence file exists: $($ev.Path)"
        Assert ($ev.SHA256 -eq (Sha256File $p)) "evidence sha256: $($ev.Path)"
        Assert ([int]$ev.Bytes -eq (Get-Item -LiteralPath $p).Length) "evidence bytes: $($ev.Path)"
    }
    $manifestText = Get-Content -LiteralPath $manifestPath -Raw
    Assert ($manifestText -notmatch '[A-Za-z]:\\') 'manifest has no absolute Windows path'
    Assert ($index.Kind -eq 'dqix-semantic-index') 'index Kind'
    Assert ($index.SchemaVersion -eq 1) 'index SchemaVersion'
    Assert ($index.RomSHA256 -eq $cp.RomSHA256) 'index RomSHA256 matches checkpoint'
    Assert ($index.Source.Inputs.Count -ge 6) 'Source.Inputs has table, checkpoint and inventory hashes'
    $hasInventory = $false
    foreach ($i in $index.Source.Inputs) { if ($i.Path -eq 'inventory:universal-inventory.json') { $hasInventory = $true } }
    Assert $hasInventory 'Source.Inputs names supplied inventory without a machine path'
    Assert ($index.Entities.Count -eq 438) "438 entities, got $($index.Entities.Count)"
    Assert ($index.Counts.Entities -eq 438) 'Counts.Entities 438'
    Assert ($index.Counts.VerifiedNames -eq 2185) "Counts.VerifiedNames 2185 (one blank helper definition has no name), got $($index.Counts.VerifiedNames)"
    Assert ($index.Counts.Ambiguous -eq 0) 'Counts.Ambiguous 0'
    if ($expectState) {
        $statePath = Join-Path $dir 'state.json'
        Assert (Test-Path -LiteralPath $statePath -PathType Leaf) 'state.json exists'
        $state = Get-Content -LiteralPath $statePath -Raw | ConvertFrom-Json
        Assert ($state.Status -eq 'complete') 'state Status complete'
        Assert ($state.SourceFingerprint -eq $manifest.SourceFingerprint) 'state fingerprint equals manifest'
    }
    $ids = New-Object 'System.Collections.Generic.List[string]'
    $verifiedNames = 0; $inferred = 0; $ambiguous = 0; $modelLinks = 0; $playLinks = 0; $textureLinks = 0; $animLinks = 0
    $validTypes = @('model','texture','animation','gameplay-record','icon','variant','map','minimap','package','equipment','monster','other')
    foreach ($e in $index.Entities) {
        $ids.Add([string]$e.EntityId)
        Assert ($e.EntityType -eq 'monster') "EntityType monster: $($e.EntityId)"
        Assert ($e.EntityId -match '^monster:\d{4}$') "EntityId format: $($e.EntityId)"
        if ($e.EntityId -eq 'monster:0900') {
            Assert ($e.Names.Count -eq 0) 'blank helper monster 0900 has no verified names'
            Assert (@($e.Metadata.UnresolvedRelationships | Where-Object { $_ -like 'name:*' }).Count -eq 5) 'blank helper monster 0900 records five unresolved empty-name reasons'
        } else {
            Assert ($e.Names.Count -eq 5) "5 language names: $($e.EntityId)"
            $langs = @($e.Names | ForEach-Object { $_.Language } | Sort-Object)
            Assert (($langs -join ',') -eq 'de,en,es,fr,it') "5 expected languages: $($e.EntityId)"
            foreach ($n in $e.Names) {
                Assert ($n.Name.Length -gt 0) "name is non-empty: $($e.EntityId)"
                Assert ($n.Kind -eq 'in-game') "name Kind in-game: $($e.EntityId)"
                Assert ($n.Confidence -eq 'verified') "name Confidence verified: $($e.EntityId)"
                Assert ($n.Evidence.Source -and $n.Evidence.Record) "name evidence source+record: $($e.EntityId)"
                Assert ($n.Name -notmatch '<[0-9a-z~:^`''>,]+>') "display name has no unresolved markup tag: $($e.EntityId) $($n.Language)"
                Assert ($n.Name -notmatch '\[(gs|g''|ges|adjf|adjm|adjn|sgl_inf_1|sgl_inf_2)\]') "display name has no grammar annotation: $($e.EntityId) $($n.Language)"
                if ($n.Confidence -eq 'verified') { $verifiedNames++ }
            }
        }
        Assert ($null -ne $e.Internal.MonsterNumber -and $null -ne $e.Internal.BestiaryNumber) "Internal numbers: $($e.EntityId)"
        foreach ($key in @('Family','Level','Hp','Attack','Defense','GeometryComplexity','TextureCount','AnimationCount','VariantCount','RenderingSupport','ExportSupport')) {
            Assert ($e.Metadata.PSObject.Properties.Name -contains $key) "Metadata key $key : $($e.EntityId)"
        }
        Assert ($null -eq $e.Metadata.RenderingSupport) 'RenderingSupport null (not tested)'
        Assert ($null -eq $e.Metadata.ExportSupport) 'ExportSupport null (not tested)'
        Assert ($null -ne $e.Metadata.GeometryComplexity) "GeometryComplexity present: $($e.EntityId)"
        Assert ([int]$e.Metadata.TextureCount -ge 1) "TextureCount >= 1: $($e.EntityId)"
        Assert ([int]$e.Metadata.AnimationCount -ge 1) "AnimationCount >= 1: $($e.EntityId)"
        if ($e.EntityId -ne 'monster:0900') { Assert (@($e.Metadata.UnresolvedRelationships).Count -eq 0) "no unresolved relation: $($e.EntityId)" }
        foreach ($r in $e.Resources) {
            Assert ($r.ResourceId -match '^fat:\d+(!\d+)*$') "ResourceId format: $($r.ResourceId)"
            Assert ($r.RelativePath.StartsWith('UNPACKED/')) "Resource RelativePath build-relative: $($r.RelativePath)"
            Assert ($r.RelativePath -notmatch '\\') 'Resource RelativePath forward slashes only'
            Assert ($r.Confidence -eq 'verified') "Resource confidence verified: $($e.EntityId)"
            Assert ($r.Evidence.Source -and $r.Evidence.Record) "Resource evidence: $($e.EntityId)"
        }
        foreach ($r in $e.Relationships) {
            Assert ($validTypes -contains $r.Type) "relationship type: $($r.Type)"
            Assert (([bool]$r.TargetResourceId) -xor ([bool]$r.TargetEntityId)) "exactly one relationship target: $($e.EntityId) $($r.Type)"
            Assert ($r.Confidence -in @('verified','inferred','ambiguous')) "relationship confidence: $($r.Confidence)"
            Assert ($r.Evidence.Source -and $r.Evidence.Record) "relationship evidence: $($e.EntityId) $($r.Type)"
            if ($r.Confidence -eq 'verified' -and $r.Type -eq 'model') { $modelLinks++ }
            if ($r.Confidence -eq 'verified' -and $r.Type -eq 'gameplay-record') { $playLinks++ }
            if ($r.Confidence -eq 'verified' -and $r.Type -eq 'texture') { $textureLinks++ }
            if ($r.Confidence -eq 'inferred' -and $r.Type -eq 'animation') { $animLinks++ }
            if ($r.Confidence -eq 'inferred') { $inferred++ }
            if ($r.Confidence -eq 'ambiguous') { $ambiguous++ }
        }
        $embedded = @($e.Resources | Where-Object { $_.Role -eq 'embedded-texture' })
        Assert ($embedded.Count -eq [int]$e.Metadata.TextureCount) "embedded-texture resource count equals TextureCount: $($e.EntityId)"
        foreach ($t in $embedded) {
            Assert ($t.ResourceId -match '^fat:\d+(!\d+)*$') "embedded texture uses containing model ResourceId: $($e.EntityId)"
        }
    }
    Assert ($modelLinks -eq 438) "438 verified model links, got $modelLinks"
    Assert ($playLinks -eq 438) "438 verified gameplay-record links, got $playLinks"
    Assert ($textureLinks -ge 438) "at least one verified texture link per monster, got $textureLinks"
    Assert ($animLinks -ge 438) "at least one inferred animation link per monster, got $animLinks"
    Assert ($verifiedNames -eq $index.Counts.VerifiedNames) 'Counts.VerifiedNames equals actual verified names'
    Assert ($inferred -eq $index.Counts.Inferred) 'Counts.Inferred equals actual inferred relationships'
    Assert ($ambiguous -eq $index.Counts.Ambiguous) 'Counts.Ambiguous equals actual ambiguous relationships'
    $sorted = New-Object 'System.Collections.Generic.List[string]'
    $sorted.AddRange($ids)
    $sorted.Sort([StringComparer]::Ordinal)
    for ($i = 0; $i -lt $ids.Count; $i++) { Assert ($ids[$i] -eq $sorted[$i]) 'Entities sorted by EntityId ordinal' }
    $slime = $index.Entities | Where-Object { $_.EntityId -eq 'monster:0001' }
    Assert ($slime.Internal.MonsterNumber -eq 1 -and $slime.Internal.BestiaryNumber -eq 1) 'slime internal/bestiary numbers separate and 1'
    Assert (($slime.Names | Where-Object { $_.Language -eq 'en' }).Name -eq 'slime') 'slime English name'
    Assert ($slime.Metadata.Hp -eq 8 -and $slime.Metadata.Attack -eq 10 -and $slime.Metadata.Defense -eq 7) 'slime gameplay stats join'
    $blast = $index.Entities | Where-Object { $_.Internal.BestiaryNumber -eq 180 -and ($_.Names | Where-Object { $_.Language -eq 'en' }).Name -eq 'blastoad' }
    Assert ($null -ne $blast) 'blastoad bestiary 180 present'
    Assert ($blast.Metadata.Hp -eq 356 -and $blast.Metadata.Attack -eq 163 -and $blast.Metadata.Defense -eq 160) 'blastoad gameplay stats join'
    Assert ($manifest.MonListCrossCheck.en.MatchedDataCodes -eq 310) 'mon_list cross-check matched 310 of 312 distinct codes in English'
    Assert (@($manifest.MonListCrossCheck.en.DisplayNameMismatchCodes).Count -eq 0) 'mon_list English display names match mon_data'
    return "validated entities=$($index.Entities.Count) verifiedNames=$verifiedNames inferred=$inferred textureLinks=$textureLinks animLinks=$animLinks"
}

# ROM-free gate mode: without -Workspace, validate the consumer contract against a synthetic
# manifest fixture (complete gate, missing/incomplete/stale/unsupported/corrupt rejection).
if ([string]::IsNullOrWhiteSpace($Workspace)) {
    if (-not ('Dqix.Working.DqixSemanticIndex' -as [type])) { . (Join-Path $PSScriptRoot 'CompileAll2.ps1') }
    $gateChecks = 0
    function AssertGate([bool]$condition, [string]$message) { if (-not $condition) { throw "FAIL: $message" }; $script:gateChecks++ }
    $temp = Join-Path ([IO.Path]::GetTempPath()) ('dqix-semantic-contract-' + [Guid]::NewGuid().ToString('N'))
    try {
        $rom = ('a' * 64)
        $ws = Join-Path $temp 'ws'
        $dir = Join-Path $ws 'SEMANTIC_INDEX'
        [void][IO.Directory]::CreateDirectory((Join-Path $ws 'checkpoint'))
        [void][IO.Directory]::CreateDirectory($dir)
        [IO.File]::WriteAllText((Join-Path $ws 'checkpoint\viewer-checkpoint.json'), ('{"SchemaVersion":1,"RomSHA256":"' + $rom + '"}'), (New-Object Text.UTF8Encoding($false)))
        $index = [ordered]@{ Kind = 'dqix-semantic-index'; SchemaVersion = 1; RomSHA256 = $rom; Source = @{ Inputs = @(@{ Path = 'inventory:universal-inventory.json'; SHA256 = ('1' * 64) }) }; Entities = @() }
        $indexPath = Join-Path $dir 'semantic-index.json'
        $utf8 = New-Object Text.UTF8Encoding($false)
        [IO.File]::WriteAllText($indexPath, ($index | ConvertTo-Json -Depth 10), $utf8)
        $manifest = [ordered]@{ Kind = 'dqix-semantic-index-manifest'; SchemaVersion = 1; Status = 'complete'; RomSHA256 = $rom; Output = @{ Path = 'semantic-index.json'; SHA256 = (Sha256File $indexPath); Bytes = (Get-Item -LiteralPath $indexPath).Length } }
        $manifestPath = Join-Path $dir 'semantic-index.manifest.json'
        $manifestText = $manifest | ConvertTo-Json -Depth 6
        [IO.File]::WriteAllText($manifestPath, $manifestText, $utf8)
        $loaded = [Dqix.Working.DqixSemanticIndex]::Load($ws, $rom)
        AssertGate ($loaded.IsLoaded -and $loaded.Status -ceq 'loaded') 'complete manifest loads'
        $fromCheckpoint = [Dqix.Working.DqixSemanticIndex]::Load($ws, '')
        AssertGate ($fromCheckpoint.IsLoaded) 'checkpoint ROM hash fallback loads'
        $missing = [Dqix.Working.DqixSemanticIndex]::Load((Join-Path $temp 'missing'), $rom)
        AssertGate ($missing.Status -ceq 'missing' -and -not $missing.IsLoaded) 'missing index rejected'
        [IO.File]::WriteAllText($manifestPath, $manifestText.Replace('complete', 'incomplete'), $utf8)
        AssertGate (([Dqix.Working.DqixSemanticIndex]::LoadFromDirectory($dir, $rom)).Status -ceq 'incomplete') 'incomplete manifest rejected'
        [IO.File]::WriteAllText($manifestPath, $manifestText.Replace($rom, ('b' * 64)), $utf8)
        AssertGate (([Dqix.Working.DqixSemanticIndex]::LoadFromDirectory($dir, $rom)).Status -ceq 'stale') 'stale manifest rejected'
        [IO.File]::WriteAllText($manifestPath, [regex]::Replace($manifestText, '"SchemaVersion"\s*:\s*1', '"SchemaVersion": 2'), $utf8)
        AssertGate (([Dqix.Working.DqixSemanticIndex]::LoadFromDirectory($dir, $rom)).Status -ceq 'unsupported') 'unsupported schema rejected'
        [IO.File]::WriteAllText($manifestPath, $manifestText, $utf8)
        [IO.File]::AppendAllText($indexPath, ' ')
        AssertGate (([Dqix.Working.DqixSemanticIndex]::LoadFromDirectory($dir, $rom)).Status -ceq 'incomplete') 'tampered index rejected'
        Remove-Item -LiteralPath $manifestPath -Force
        AssertGate (([Dqix.Working.DqixSemanticIndex]::LoadFromDirectory($dir, $rom)).Status -ceq 'missing') 'index without manifest rejected'
        Write-Output "PASS: $gateChecks semantic index consumer contract checks (synthetic ROM-free fixture); run with -Workspace <prepared build> for the real generator test"
    } finally {
        if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp -Recurse -Force }
    }
    return
}

$temp = $null
try {
    if ($ExistingOnly) {
        if (-not $IndexDir) { $IndexDir = Join-Path $Workspace 'SEMANTIC_INDEX' }
        $result = Check-Index $IndexDir $Workspace $true
        Write-Output "PASS existing index: $result"
    } else {
        if (-not $InventoryPath) { $InventoryPath = Join-Path $Workspace 'UNIVERSAL_INVENTORY\universal-inventory.json' }
        Assert (Test-Path -LiteralPath $InventoryPath -PathType Leaf) "InventoryPath exists: $InventoryPath"
        $temp = Join-Path ([IO.Path]::GetTempPath()) ('dqix-semantic-index-test-' + [Guid]::NewGuid().ToString('N'))
        $first = & $script -Workspace $Workspace -InventoryPath $InventoryPath -Out $temp -Force
        Assert ($first -like 'complete *') "first generation complete: $first"
        $result = Check-Index $temp $Workspace $true
        $second = & $script -Workspace $Workspace -InventoryPath $InventoryPath -Out $temp
        Assert ($second -like 'unchanged *') "second generation unchanged: $second"
        $result2 = Check-Index $temp $Workspace $true
        # Simulate an interrupted previous run: state is complete but the manifest marker is incomplete.
        $manifestPath = Join-Path $temp 'semantic-index.manifest.json'
        $manifestText = [IO.File]::ReadAllText($manifestPath)
        $incompleteText = $manifestText.Replace('"Status": "complete"', '"Status": "incomplete"')
        Assert ($incompleteText -ne $manifestText) 'test changed manifest status to incomplete'
        [IO.File]::WriteAllText($manifestPath, $incompleteText, (New-Object Text.UTF8Encoding($false)))
        $third = & $script -Workspace $Workspace -InventoryPath $InventoryPath -Out $temp
        Assert ($third -like 'complete *') "incomplete marker forces rebuild: $third"
        $result3 = Check-Index $temp $Workspace $true
        Write-Output "PASS generated and validated: $result; incremental: $($second.Split(' ')[0]); recovery: rebuilt; $result3"
    }
} finally {
    if ($temp -and (Test-Path -LiteralPath $temp)) { Remove-Item -LiteralPath $temp -Recurse -Force }
}
