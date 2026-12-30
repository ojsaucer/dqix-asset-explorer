<#
.SYNOPSIS
Targeted check of the v1 semantic index generator and output contract.

.DESCRIPTION
Runs in Windows PowerShell 5.1. With no -ExistingOnly, builds into a temporary directory outside the
workspace, validates the contract and real monster/equipment/item coverage, runs the generator again
to prove the incremental unchanged path, then removes the temporary directory. With -ExistingOnly,
validates an already generated index directory (default <Workspace>\SEMANTIC_INDEX).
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
Add-Type -AssemblyName System.Web.Extensions
function Read-Json([string]$path) {
    $serializer = New-Object System.Web.Script.Serialization.JavaScriptSerializer
    $serializer.MaxJsonLength = [int]::MaxValue
    return $serializer.DeserializeObject([IO.File]::ReadAllText($path, [Text.Encoding]::UTF8))
}
$repo = Split-Path -Parent $PSScriptRoot
$script = Join-Path $repo 'scripts\Build-DqixSemanticIndex.ps1'
function Assert([bool]$condition, [string]$message) { if (-not $condition) { throw "FAIL: $message" } }
function Inc([hashtable]$map, [string]$key) {
    if (-not $map.ContainsKey($key)) { $map[$key] = 0 }
    $map[$key] = [int]$map[$key] + 1
}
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
    $cp = Read-Json (Join-Path $workspace 'checkpoint\viewer-checkpoint.json')
    $manifest = Read-Json $manifestPath
    $index = Read-Json $indexPath
    Assert ($manifest.Kind -eq 'dqix-semantic-index-manifest') 'manifest Kind'
    Assert ($manifest.SchemaVersion -eq 1) 'manifest SchemaVersion'
    Assert ($manifest.Status -eq 'complete') 'manifest Status complete'
    Assert ($manifest.RomSHA256 -eq $cp.RomSHA256) 'manifest RomSHA256 matches checkpoint'
    Assert ($index.Generator -eq 'DqixSemanticIndexGenerator/1.4') "index Generator 1.4, got $($index.Generator)"
    Assert ($manifest.Output.SHA256 -eq (Sha256File $indexPath)) 'manifest output sha256 matches index file'
    Assert ([int]$manifest.Output.Bytes -eq (Get-Item -LiteralPath $indexPath).Length) 'manifest output byte count'
    foreach ($ev in $manifest.Evidence) {
        $p = Join-Path $dir ($ev.Path -replace '/', '\')
        Assert (Test-Path -LiteralPath $p -PathType Leaf) "evidence file exists: $($ev.Path)"
        Assert ($ev.SHA256 -eq (Sha256File $p)) "evidence sha256: $($ev.Path)"
        Assert ([int]$ev.Bytes -eq (Get-Item -LiteralPath $p).Length) "evidence bytes: $($ev.Path)"
    }
    Assert (@($manifest.Evidence | Where-Object { $_.Path -eq 'evidence/equipment-item-names.tsv' }).Count -eq 1) 'equipment-item-names.tsv evidence listed'
    Assert (@($manifest.Evidence | Where-Object { $_.Path -eq 'evidence/equipment-item-links.tsv' }).Count -eq 1) 'equipment-item-links.tsv evidence listed'
    Assert (@($manifest.Evidence | Where-Object { $_.Path -eq 'evidence/equipment-item-relationships.tsv' }).Count -eq 1) 'equipment-item-relationships.tsv evidence listed'
    $manifestText = [IO.File]::ReadAllText($manifestPath, [Text.Encoding]::UTF8)
    Assert ($manifestText -notmatch '[A-Za-z]:\\') 'manifest has no absolute Windows path'
    Assert ($index.Kind -eq 'dqix-semantic-index') 'index Kind'
    Assert ($index.SchemaVersion -eq 1) 'index SchemaVersion (no bump: equipment/item types already in v1)'
    Assert ($index.RomSHA256 -eq $cp.RomSHA256) 'index RomSHA256 matches checkpoint'
    Assert ($index.Source.Inputs.Count -ge 17) 'Source.Inputs has table, checkpoint, inventory and equipment/item archive hashes'
    $hasInventory = $false
    foreach ($i in $index.Source.Inputs) { if ($i.Path -eq 'inventory:universal-inventory.json') { $hasInventory = $true } }
    Assert $hasInventory 'Source.Inputs names supplied inventory without a machine path'
    Assert ($index.Entities.Count -eq 2560) "2560 entities, got $($index.Entities.Count)"
    Assert ($index.Counts.Entities -eq 2560) 'Counts.Entities 2560'
    Assert ($index.Counts.VerifiedNames -eq 12795) "Counts.VerifiedNames 12795, got $($index.Counts.VerifiedNames)"
    Assert ($index.Counts.Inferred -eq 15537) "Counts.Inferred 15537, got $($index.Counts.Inferred)"
    Assert ($index.Counts.Ambiguous -eq 6) "Counts.Ambiguous 6 (3 shared visual asset links x 2 entity sets), got $($index.Counts.Ambiguous)"
    if ($expectState) {
        $statePath = Join-Path $dir 'state.json'
        Assert (Test-Path -LiteralPath $statePath -PathType Leaf) 'state.json exists'
        $state = Read-Json $statePath
        Assert ($state.Status -eq 'complete') 'state Status complete'
        Assert ($state.SourceFingerprint -eq $manifest.SourceFingerprint) 'state fingerprint equals manifest'
    }
    $ids = New-Object 'System.Collections.Generic.List[string]'
    $entitiesById = @{}
    foreach ($e in $index.Entities) {
        $eid = [string]$e.EntityId
        Assert (-not $entitiesById.ContainsKey($eid)) "EntityId unique: $eid"
        $entitiesById[$eid] = $e
    }
    $verifiedNames = 0; $inferred = 0; $ambiguous = 0
    $monsterVerifiedNames = 0; $monsterModelLinks = 0; $monsterPlayLinks = 0; $monsterTextureLinks = 0; $monsterAnimLinks = 0
    $monsterCount = 0; $equipCount = 0; $itemCount = 0
    $equipNamesByLang = @{}; $itemNamesByLang = @{}
    $equipAvail = @{}; $itemAvail = @{}
    $equipIconLinked = 0; $itemIconLinked = 0
    $equipSharedAssets = 0; $itemSharedAssets = 0
    $equipUnresolvedEntities = 0; $itemUnresolvedEntities = 0
    $equipMultiModel = 0; $itemMultiModel = 0
    $validTypes = @('model','texture','animation','gameplay-record','icon','variant','map','minimap','package','equipment','monster','other')
    $validCategories = @('weapon','shield','body','legwear','head','gloves','footwear','accessory','tool')
    $validAvail = @('verified','inferred','ambiguous','shared-visual-asset','no-dedicated-model')
    $validWeaponTypes = @('sword','spear','knife','wand','whip','stave','claw','fan','axe','hammer','boomerang','bow')
    foreach ($e in $index.Entities) {
        $eid = [string]$e.EntityId
        $ids.Add($eid)
        Assert ($e.EntityType -in @('monster','equipment','item')) "EntityType monster/equipment/item: $eid"
        Assert ($e.Names -is [System.Array] -or $null -ne $e.Names) "Names array: $eid"
        if ($e.EntityType -eq 'monster') {
            $monsterCount++
            Assert ($eid -match '^monster:\d{4}$') "EntityId format: $eid"
            if ($eid -eq 'monster:0900') {
                Assert (@($e.Names).Count -eq 0) 'blank helper monster 0900 has no verified names'
                Assert (@($e.Metadata.UnresolvedRelationships | Where-Object { $_ -like 'name:*' }).Count -eq 5) 'blank helper monster 0900 records five unresolved empty-name reasons'
            } else {
                Assert (@($e.Names).Count -eq 5) "5 language names: $eid"
                $langs = @($e.Names | ForEach-Object { $_.Language } | Sort-Object)
                Assert (($langs -join ',') -eq 'de,en,es,fr,it') "5 expected languages: $eid"
                foreach ($n in $e.Names) {
                    Assert ($n.Name.Length -gt 0) "name is non-empty: $eid"
                    Assert ($n.Kind -eq 'in-game') "name Kind in-game: $eid"
                    Assert ($n.Confidence -eq 'verified') "name Confidence verified: $eid"
                    Assert ($n.Evidence.Source -and $n.Evidence.Record) "name evidence source+record: $eid"
                    Assert ($n.Name -notmatch '<[0-9a-z~:^`''>,]+>') "display name has no unresolved markup tag: $eid $($n.Language)"
                    Assert ($n.Name -notmatch '\[(gs|g''|ges|adjf|adjm|adjn|sgl_inf_1|sgl_inf_2)\]') "display name has no grammar annotation: $eid $($n.Language)"
                    if ($n.Confidence -eq 'verified') { $verifiedNames++; $monsterVerifiedNames++ }
                }
            }
            Assert ($null -ne $e.Internal.MonsterNumber -and $null -ne $e.Internal.BestiaryNumber) "Internal numbers: $eid"
            foreach ($key in @('Family','Level','Hp','Attack','Defense','GeometryComplexity','TextureCount','AnimationCount','VariantCount','RenderingSupport','ExportSupport')) {
                Assert ($e.Metadata.ContainsKey($key)) "Metadata key $key : $eid"
            }
            Assert ($null -eq $e.Metadata.RenderingSupport) 'RenderingSupport null (not tested)'
            Assert ($null -eq $e.Metadata.ExportSupport) 'ExportSupport null (not tested)'
            Assert ($null -ne $e.Metadata.GeometryComplexity) "GeometryComplexity present: $eid"
            Assert ([int]$e.Metadata.TextureCount -ge 1) "TextureCount >= 1: $eid"
            Assert ([int]$e.Metadata.AnimationCount -ge 1) "AnimationCount >= 1: $eid"
            if ($eid -ne 'monster:0900') { Assert (@($e.Metadata.UnresolvedRelationships).Count -eq 0) "no unresolved relation: $eid" }
            foreach ($r in $e.Resources) {
                Assert ($r.ResourceId -match '^fat:\d+(!\d+)*$') "ResourceId format: $eid"
                Assert ($r.RelativePath.StartsWith('UNPACKED/')) "Resource RelativePath build-relative: $eid $($r.RelativePath)"
                Assert ($r.RelativePath -notmatch '\\') 'Resource RelativePath forward slashes only'
                Assert ($r.Confidence -eq 'verified') "Resource confidence verified: $eid"
                Assert ($r.Evidence.Source -and $r.Evidence.Record) "Resource evidence: $eid"
            }
            foreach ($r in $e.Relationships) {
                Assert ($validTypes -contains $r.Type) "relationship type: $($r.Type)"
                Assert (([bool]$r.TargetResourceId) -xor ([bool]$r.TargetEntityId)) "exactly one relationship target: $eid $($r.Type)"
                Assert ($r.Confidence -in @('verified','inferred','ambiguous')) "relationship confidence: $($r.Confidence)"
                Assert ($r.Evidence.Source -and $r.Evidence.Record) "relationship evidence: $eid $($r.Type)"
                if ($r.Confidence -eq 'verified' -and $r.Type -eq 'model') { $monsterModelLinks++ }
                if ($r.Confidence -eq 'verified' -and $r.Type -eq 'gameplay-record') { $monsterPlayLinks++ }
                if ($r.Confidence -eq 'verified' -and $r.Type -eq 'texture') { $monsterTextureLinks++ }
                if ($r.Confidence -eq 'inferred' -and $r.Type -eq 'animation') { $monsterAnimLinks++ }
                if ($r.Confidence -eq 'inferred') { $inferred++ }
                if ($r.Confidence -eq 'ambiguous') { $ambiguous++ }
            }
            $embedded = @($e.Resources | Where-Object { $_.Role -eq 'embedded-texture' })
            Assert ($embedded.Count -eq [int]$e.Metadata.TextureCount) "embedded-texture resource count equals TextureCount: $eid"
            foreach ($t in $embedded) {
                Assert ($t.ResourceId -match '^fat:\d+(!\d+)*$') "embedded texture uses containing model ResourceId: $eid"
            }
        } else {
            $isEquip = $e.EntityType -eq 'equipment'
            $prefix = if ($isEquip) { 'equipment' } else { 'item' }
            if ($isEquip) { $equipCount++ } else { $itemCount++ }
            Assert ($eid -match "^$prefix`:\d{5}$") "EntityId format: $eid"
            $idNum = [int]($eid.Substring($eid.IndexOf(':') + 1))
            Assert ([int]$e.Internal.ItemId -eq $idNum) "Internal.ItemId matches EntityId: $eid"
            if ($isEquip) {
                Assert ($null -ne $e.Internal.EquipmentId -and $null -ne $e.Internal.EquipmentEntryIndex) "equipment internal ids: $eid"
            }
            Assert (@($e.Names).Count -eq 5) "5 language names: $eid"
            $langs = @($e.Names | ForEach-Object { $_.Language } | Sort-Object)
            Assert (($langs -join ',') -eq 'de,en,es,fr,it') "5 expected languages: $eid"
            foreach ($n in $e.Names) {
                Assert ($n.Name.Length -gt 0) "name is non-empty: $eid"
                Assert ($n.Kind -eq 'in-game') "name Kind in-game: $eid"
                Assert ($n.Confidence -eq 'verified') "name Confidence verified: $eid"
                Assert ($n.Evidence.Source -and $n.Evidence.Record) "name evidence source+record: $eid"
                Assert ($n.Name -notmatch '<[0-9a-z~:^`''>,]+>') "display name has no unresolved markup tag: $eid $($n.Language)"
                Assert ($n.Name -notmatch '\[(gs|g''|ges|adjf|adjm|adjn|sgl_inf_1|sgl_inf_2)\]') "display name has no grammar annotation: $eid $($n.Language)"
                Assert ($n.Name -notmatch '<,[^>]*>') "display name has no comma markup tag: $eid $($n.Language)"
                $verifiedNames++
                if ($isEquip) { Inc $equipNamesByLang $n.Language } else { Inc $itemNamesByLang $n.Language }
            }
            foreach ($key in @('Category','WeaponType','Attack','Defense','Price','PriceWord','PriceCode','PriceConfidence','PriceStatus','SellPrice','SellPriceStatus','VocationCompatibility','VocationCompatibilityStatus','VocationCompatibilityConfidence','VocationCompatibilityReason','CharacterRestrictions','CharacterRestrictionsStatus','CharacterRestrictionsConfidence','ModelAvailability','SharedModelGroup','SharedModelGroupConfidence','TechnicalFilename','TechnicalFilenameConfidence','TechnicalFilenameStatus','TechnicalFilenameReason','UsedByWordRaw','ModelSelection','ModelVariants','ModelLinks','TextureDependencies','ItemIcon','SharedVisualAssets','SharedModelItemIds','UnresolvedRelationships','RenderingSupport','ExportSupport','WeaponKindStored','WeaponTypeConfidence','EquipmentEntryIndex','StatsRecordIndex','BlockChanceTenthPercent','EvasionTenthPercent','CriticalTenthPercent','Deftness','Agility','MagicalMight','MagicalMending','MaxHp','MaxMp','VocationsMask')) {
                Assert ($e.Metadata.ContainsKey($key)) "Metadata key $key : $eid"
            }
            Assert ($null -eq $e.Metadata.RenderingSupport -and $null -eq $e.Metadata.ExportSupport) "RenderingSupport/ExportSupport null: $eid"
            Assert ($null -ne $e.Metadata.SellPrice -and [int]$e.Metadata.SellPrice -ge 0 -and $e.Metadata.SellPriceStatus -eq 'verified') "SellPrice verified: $eid"
            $m = $e.Metadata
            if ($isEquip -or ($m.Category -ne 'tool' -and $null -ne $m.Category)) {
                if ($m.Category -eq 'weapon' -or $m.Category -eq 'shield') {
                    Assert ($null -eq $m.VocationCompatibility -and $m.VocationCompatibilityStatus -eq 'unresolved' -and $null -eq $m.VocationCompatibilityConfidence) "weapon/shield vocation unresolved: $eid"
                } else {
                    Assert ($null -ne $m.VocationCompatibility -and $m.VocationCompatibility.Confidence -eq 'inferred' -and $m.VocationCompatibilityStatus -eq 'inferred' -and [int]$m.VocationCompatibility.Mask -eq [int]$m.VocationsMask -and @($m.VocationCompatibility.Vocations).Count -gt 0) "category 2..7 vocation inferred: $eid"
                }
                Assert ($null -ne $m.CharacterRestrictions -and $m.CharacterRestrictions.Confidence -eq 'inferred' -and $m.CharacterRestrictionsStatus -eq 'inferred') "character restrictions inferred: $eid"
                Assert ($null -ne $m.TechnicalFilename -or $m.TechnicalFilenameStatus -eq 'unresolved') "technical filename present or unresolved: $eid"
                Assert ($null -eq $m.SharedModelGroup -or $m.SharedModelGroupConfidence -eq 'inferred') "shared model group confidence: $eid"
            } else {
                Assert ($null -eq $m.VocationCompatibility -and $m.VocationCompatibilityStatus -eq 'unresolved') "tool vocation unresolved: $eid"
                Assert ($null -eq $m.CharacterRestrictions -and $m.CharacterRestrictionsStatus -eq 'unresolved') "tool restrictions unresolved: $eid"
            }
            $cat = [string]$e.Metadata.Category
            Assert ($validCategories -contains $cat) "Category valid: $eid $cat"
            $avail = [string]$e.Metadata.ModelAvailability
            Assert ($validAvail -contains $avail) "ModelAvailability valid: $eid $avail"
            if ($isEquip) { Inc $equipAvail $avail } else { Inc $itemAvail $avail }
            if ($cat -eq 'weapon') {
                Assert ($validWeaponTypes -contains [string]$e.Metadata.WeaponType) "weapon has verified-list weapon type: $eid $($e.Metadata.WeaponType)"
                Assert ($null -ne $e.Metadata.WeaponKindStored -and [int]$e.Metadata.WeaponKindStored -ge 1 -and [int]$e.Metadata.WeaponKindStored -le 12) "weapon stored kind 1..12: $eid"
                Assert ($e.Metadata.WeaponTypeConfidence -eq 'inferred') "weapon type confidence inferred: $eid"
            } else {
                Assert ($null -eq $e.Metadata.WeaponType -and $null -eq $e.Metadata.WeaponKindStored -and $null -eq $e.Metadata.WeaponTypeConfidence) "non-weapon WeaponType null-unknown: $eid"
            }
            if ($cat -eq 'tool') {
                Assert ($null -eq $e.Metadata.Attack -and $null -eq $e.Metadata.Defense) "tool Attack/Defense null-unknown: $eid"
                Assert ($avail -eq 'no-dedicated-model') "tool has no dedicated model: $eid"
                Assert (@($e.Metadata.UnresolvedRelationships | Where-Object { $_ -like 'model:*' }).Count -ge 1) "tool records no-model unresolved: $eid"
            } else {
                Assert ($null -ne $e.Metadata.Attack -and $null -ne $e.Metadata.Defense) "equipment Attack/Defense present: $eid"
                if ($avail -eq 'no-dedicated-model') {
                    Assert (@($e.Metadata.UnresolvedRelationships | Where-Object { $_ -like 'model:*' }).Count -ge 1) "no-model item records unresolved model reason: $eid"
                }
            }
            if ([int]$e.Metadata.PriceCode -eq 0) { Assert ($null -eq $e.Metadata.Price) "Price null when price code 0: $eid" }
            else { Assert ($null -ne $e.Metadata.Price -and [int]$e.Metadata.Price -ge 0) "Price present when price code non-zero: $eid" }
            Assert ($e.Metadata.ModelSelection.ContainsKey('CategoryTable')) "ModelSelection fields: $eid"
            Assert ($e.Metadata.ModelSelection.CategoryTable -eq ("itemdt_" + [string]$e.Metadata.CategoryLetter)) "ModelSelection category table: $eid"
            Assert ($e.Metadata.ModelVariants.ContainsKey('Field') -and $e.Metadata.ModelVariants.ContainsKey('Menu')) "ModelVariants field/menu: $eid"
            $modelRels = 0
            foreach ($r in $e.Resources) {
                Assert ($r.ResourceId -match '^fat:\d+(!\d+)*$') "ResourceId format: $eid"
                Assert ($r.RelativePath.StartsWith('UNPACKED/')) "Resource RelativePath build-relative: $eid $($r.RelativePath)"
                Assert ($r.RelativePath -notmatch '\\') 'Resource RelativePath forward slashes only'
                Assert ($r.Confidence -in @('verified','inferred','ambiguous')) "Resource confidence class: $eid $($r.Confidence)"
                Assert ($r.Evidence.Source -and $r.Evidence.Record) "Resource evidence source+record: $eid"
                Assert (-not [string]::IsNullOrEmpty([string]$r.Role)) "Resource role non-empty: $eid"
            }
            $resIds = @{}
            foreach ($r in $e.Resources) { $resIds[[string]$r.ResourceId] = $true }
            foreach ($r in $e.Relationships) {
                Assert ($validTypes -contains $r.Type) "relationship type: $eid $($r.Type)"
                Assert (([bool]$r.TargetResourceId) -xor ([bool]$r.TargetEntityId)) "exactly one relationship target: $eid $($r.Type)"
                Assert ($r.Confidence -in @('verified','inferred','ambiguous')) "relationship confidence: $eid $($r.Type)"
                Assert ($r.Evidence.Source -and $r.Evidence.Record) "relationship evidence source+record: $eid $($r.Type)"
                if ($r.TargetResourceId) { Assert ($resIds.ContainsKey([string]$r.TargetResourceId)) "relationship resource target listed in entity resources: $eid $($r.TargetResourceId)" }
                if ($r.TargetEntityId) { Assert ($entitiesById.ContainsKey([string]$r.TargetEntityId)) "relationship entity target exists: $eid $($r.TargetEntityId)" }
                if ($r.Type -eq 'model') { $modelRels++ }
                if ($r.Type -eq 'icon') {
                    Assert ($r.Confidence -eq 'inferred') "icon relationship inferred: $eid"
                    if ($isEquip) { $equipIconLinked++ } else { $itemIconLinked++ }
                }
                if ($r.Type -eq 'other') {
                    Assert ($r.Confidence -eq 'ambiguous') "shared visual asset extra link ambiguous: $eid"
                    $sharedRes = @($e.Resources | Where-Object { $_.ResourceId -eq $r.TargetResourceId -and $_.Role -eq 'shared-visual-asset' -and $_.Confidence -eq 'verified' })
                    Assert ($sharedRes.Count -ge 1) "shared visual asset resource present: $eid $($r.TargetResourceId)"
                }
                if ($r.Confidence -eq 'inferred') { $inferred++ }
                if ($r.Confidence -eq 'ambiguous') { $ambiguous++ }
            }
            if ($modelRels -ge 2) { if ($isEquip) { $equipMultiModel++ } else { $itemMultiModel++ } }
            if ($avail -eq 'verified' -or $avail -eq 'inferred') {
                Assert ($modelRels -ge 1) "model availability $avail has model relationship: $eid"
            }
            if ($null -ne $e.Metadata.ItemIcon) {
                Assert ($e.Metadata.ItemIcon.ResourceId -match '^fat:\d+(!\d+)*$') "ItemIcon ResourceId: $eid"
                Assert ($e.Metadata.ItemIcon.Confidence -eq 'inferred') "ItemIcon confidence inferred: $eid"
                Assert ($e.Metadata.ItemIcon.RelativePath.StartsWith('UNPACKED/data/data/ani/d_')) "ItemIcon path: $eid"
            } else {
                Assert (@($e.Metadata.UnresolvedRelationships | Where-Object { $_ -like 'icon:*' }).Count -ge 1) "missing icon recorded unresolved: $eid"
            }
            $sharedList = @($e.Metadata.SharedVisualAssets)
            if ($isEquip) { $equipSharedAssets += $sharedList.Count } else { $itemSharedAssets += $sharedList.Count }
            foreach ($s in $sharedList) { Assert ($s.Member -and $s.ResourceId -and $s.Confidence -in @('verified','inferred','ambiguous')) "shared visual asset entry fields: $eid" }
            if (@($e.Metadata.UnresolvedRelationships).Count -gt 0) {
                if ($isEquip) { $equipUnresolvedEntities++ } else { $itemUnresolvedEntities++ }
            }
        }
    }
    Assert ($monsterCount -eq 438) "438 monsters, got $monsterCount"
    Assert ($equipCount -eq 944) "944 equipment definitions, got $equipCount"
    Assert ($itemCount -eq 1178) "1178 item definitions, got $itemCount"
    Assert ($monsterVerifiedNames -eq 2185) "2185 monster verified names, got $monsterVerifiedNames"
    Assert ($monsterModelLinks -eq 438) "438 monster verified model links, got $monsterModelLinks"
    Assert ($monsterPlayLinks -eq 438) "438 monster verified gameplay-record links, got $monsterPlayLinks"
    Assert ($monsterTextureLinks -ge 438) "at least one verified texture link per monster, got $monsterTextureLinks"
    Assert ($monsterAnimLinks -ge 438) "at least one inferred animation link per monster, got $monsterAnimLinks"
    Assert ($verifiedNames -eq $index.Counts.VerifiedNames) 'Counts.VerifiedNames equals actual verified names'
    Assert ($inferred -eq $index.Counts.Inferred) 'Counts.Inferred equals actual inferred relationships'
    Assert ($ambiguous -eq $index.Counts.Ambiguous) 'Counts.Ambiguous equals actual ambiguous relationships'
    $sorted = New-Object 'System.Collections.Generic.List[string]'
    $sorted.AddRange($ids)
    $sorted.Sort([StringComparer]::Ordinal)
    for ($i = 0; $i -lt $ids.Count; $i++) { Assert ($ids[$i] -eq $sorted[$i]) 'Entities sorted by EntityId ordinal' }

    # Monster sample checks (unchanged from the v1.0 baseline).
    $slime = $entitiesById['monster:0001']
    Assert ($slime.Internal.MonsterNumber -eq 1 -and $slime.Internal.BestiaryNumber -eq 1) 'slime internal/bestiary numbers separate and 1'
    Assert (($slime.Names | Where-Object { $_.Language -eq 'en' }).Name -eq 'slime') 'slime English name'
    Assert ($slime.Metadata.Hp -eq 8 -and $slime.Metadata.Attack -eq 10 -and $slime.Metadata.Defense -eq 7) 'slime gameplay stats join'
    $blast = @($index.Entities | Where-Object { $_.EntityType -eq 'monster' }) | Where-Object { $_.Internal.BestiaryNumber -eq 180 -and ($_.Names | Where-Object { $_.Language -eq 'en' }).Name -eq 'blastoad' }
    Assert ($null -ne $blast) 'blastoad bestiary 180 present'
    Assert ($blast.Metadata.Hp -eq 356 -and $blast.Metadata.Attack -eq 163 -and $blast.Metadata.Defense -eq 160) 'blastoad gameplay stats join'
    Assert ($manifest.MonListCrossCheck.en.MatchedDataCodes -eq 310) 'mon_list cross-check matched 310 of 312 distinct codes in English'
    Assert (@($manifest.MonListCrossCheck.en.DisplayNameMismatchCodes).Count -eq 0) 'mon_list English display names match mon_data'
    Assert ($manifest.DistinctModelCodes -eq 312) 'manifest monster DistinctModelCodes stays 312'
    Assert (@($manifest.Unresolved).Count -eq 5 -and [int]$manifest.UnresolvedCount -eq 5) 'manifest monster Unresolved list stays 5'

    # Equipment and item contract checks.
    foreach ($lang in @('de','en','es','fr','it')) {
        Assert ($equipNamesByLang[$lang] -eq 944) "944 equipment names in $lang"
        Assert ($itemNamesByLang[$lang] -eq 1178) "1178 item names in $lang"
    }
    Assert ($equipAvail['verified'] -eq 5 -and $equipAvail['inferred'] -eq 887 -and -not $equipAvail.ContainsKey('ambiguous') -and -not $equipAvail.ContainsKey('shared-visual-asset') -and $equipAvail['no-dedicated-model'] -eq 52) 'equipment model classes 5/887/0/0/52'
    Assert ($itemAvail['verified'] -eq 5 -and $itemAvail['inferred'] -eq 887 -and -not $itemAvail.ContainsKey('ambiguous') -and -not $itemAvail.ContainsKey('shared-visual-asset') -and $itemAvail['no-dedicated-model'] -eq 286) 'item model classes 5/887/0/0/286'
    Assert ($equipIconLinked -eq 944 -and $itemIconLinked -eq 1176) "icon linked equipment 944 item 1176, got $equipIconLinked/$itemIconLinked"
    Assert ($equipSharedAssets -eq 182 -and $itemSharedAssets -eq 182) "shared visual asset links 182 per set, got $equipSharedAssets/$itemSharedAssets"
    Assert ($equipMultiModel -gt 0 -and $itemMultiModel -gt 0) 'many-to-many: items carry more than one model link (field+menu)'
    Assert ($equipUnresolvedEntities -eq 52 -and $itemUnresolvedEntities -eq 286) "explicit unresolved entity counts 52/286, got $equipUnresolvedEntities/$itemUnresolvedEntities"
    $cov = $manifest.EquipmentItemCoverage
    Assert ($null -ne $cov) 'manifest EquipmentItemCoverage present'
    Assert ($cov.Equipment.Definitions -eq 944 -and $cov.Items.Definitions -eq 1178) 'manifest coverage definitions'
    Assert ($cov.Equipment.ModelClasses.verified -eq 5 -and $cov.Equipment.ModelClasses.inferred -eq 887 -and $cov.Equipment.ModelClasses.ambiguous -eq 0 -and $cov.Equipment.ModelClasses.shared_visual_asset -eq 0 -and $cov.Equipment.ModelClasses.no_dedicated_model -eq 52) 'manifest equipment model classes'
    Assert ($cov.Items.ModelClasses.verified -eq 5 -and $cov.Items.ModelClasses.inferred -eq 887 -and $cov.Items.ModelClasses.ambiguous -eq 0 -and $cov.Items.ModelClasses.shared_visual_asset -eq 0 -and $cov.Items.ModelClasses.no_dedicated_model -eq 286) 'manifest item model classes'
    Assert ($cov.Equipment.IconLinked -eq 944 -and $cov.Equipment.IconMissing -eq 0 -and $cov.Items.IconLinked -eq 1176 -and $cov.Items.IconMissing -eq 2) 'manifest icon coverage'
    Assert ($cov.Equipment.SharedVisualAssetLinks -eq 182 -and $cov.Items.SharedVisualAssetLinks -eq 182) 'manifest shared visual asset links'
    Assert ($cov.Equipment.UnresolvedCount -eq $equipUnresolvedEntities -and $cov.Items.UnresolvedCount -eq $itemUnresolvedEntities) 'manifest unresolved entity counts'
    Assert (@($cov.Unresolved).Count -eq 286) "manifest equipment/item unresolved list 286, got $(@($cov.Unresolved).Count)"
    Assert (@($cov.TableNotes | Where-Object { $_ -like '*itemdt_b_es.nat names block holds 180 names for 183 entries*' }).Count -eq 1) 'itemdt_b_es names block note recorded'
    $s6 = $cov.Section6Metadata
    Assert ($null -ne $s6 -and @($cov.NewFields).Count -eq 8) 'manifest section 6 metadata and new fields present'
    Assert ($s6.Fields.InGameName.verified -eq 944 -and $s6.Fields.Category.verified -eq 944 -and $s6.Fields.Attack.verified -eq 944 -and $s6.Fields.Defense.verified -eq 944) 'section 6 name/category/attack/defense counts'
    Assert ($s6.Fields.Price.verified -eq 831 -and $s6.Fields.Price.unresolved -eq 113) 'section 6 Price counts 831/113'
    Assert ($s6.Fields.VocationCompatibility.inferred -eq 631 -and $s6.Fields.VocationCompatibility.unresolved -eq 313) 'section 6 VocationCompatibility counts 631/313'
    Assert ($s6.Fields.CharacterRestrictions.inferred -eq 944) 'section 6 CharacterRestrictions 944 inferred'
    Assert ($s6.Fields.TechnicalFilename.verified -eq 5 -and $s6.Fields.TechnicalFilename.inferred -eq 887 -and $s6.Fields.TechnicalFilename.unresolved -eq 52) 'section 6 TechnicalFilename counts 5/887/52'
    Assert ($s6.Fields.WeaponType.inferred -eq 268 -and $s6.Fields.WeaponType.not_applicable -eq 676) 'section 6 WeaponType counts 268/676'
    Assert ($s6.VocationCompatibilityByCategory.weapon.unresolved -eq 268 -and $s6.VocationCompatibilityByCategory.shield.unresolved -eq 45 -and $s6.VocationCompatibilityByCategory.body.inferred -eq 183 -and $s6.VocationCompatibilityByCategory.accessory.inferred -eq 52) 'section 6 vocation by category'
    Assert ($s6.CharacterRestrictions.Both -eq 823 -and $s6.CharacterRestrictions.MaleOnly -eq 40 -and $s6.CharacterRestrictions.FemaleOnly -eq 81 -and $s6.CharacterRestrictions.Neither -eq 0 -and $s6.CharacterRestrictions.ProtagonistOnly -eq 8 -and $s6.CharacterRestrictions.SexLockNotLiftedByAccessory18048 -eq 20) 'section 6 character restriction breakdown'
    Assert ($s6.SharedModelGroups.EquipmentWithGroup -eq 305 -and $s6.SharedModelGroups.EquipmentWithoutGroup -eq 639) 'section 6 shared model groups 305/639'
    Assert ($s6.SellPrice.Included -eq $true -and $s6.SellPrice.Status -eq 'verified' -and $s6.SellPrice.Rule -like '*+0x06*' -and $s6.SellPrice.Proof.'20004_copper_sword' -eq 15 -and $s6.SellPrice.Proof.'20500_bamboo_lance' -eq 8 -and $s6.SellPrice.Proof.'20403_oak_staff' -eq 12 -and $s6.SellPrice.Proof.'13005_plain_clothes' -eq 3) 'section 6 SellPrice verified with ROM +0x06 proof rows'
    Assert ($s6.BeforeAfter.Before.EquipmentUnresolvedEntities -eq 246 -and $s6.BeforeAfter.Before.ItemUnresolvedEntities -eq 480 -and $s6.BeforeAfter.Before.TextureMaterialBindingParseFailures -eq 2) 'section 6 before counts'
    Assert ($s6.BeforeAfter.After.EquipmentUnresolvedEntities -eq 52 -and $s6.BeforeAfter.After.ItemUnresolvedEntities -eq 286 -and $s6.BeforeAfter.After.TextureMaterialBindingParseFailures -eq 0) 'section 6 after counts'
    Assert ($s6.BeforeAfter.Before.VocationCompatibilityNull -eq 944 -and $s6.BeforeAfter.Before.CharacterRestrictionsNull -eq 944 -and $s6.BeforeAfter.Before.TechnicalFilenameAbsent -eq 944) 'section 6 before absent counts'
    foreach ($tid in @('equipment:13028','equipment:20812')) {
        Assert (@($entitiesById[$tid].Metadata.UnresolvedRelationships | Where-Object { $_ -like '*material binding parse failed*' }).Count -eq 0) "no material binding parse failure: $tid"
        Assert (@($entitiesById[$tid].Metadata.UnresolvedRelationships).Count -eq 0) "closed texture entity has no unresolved relation: $tid"
    }
    foreach ($lang in @('de','en','es','fr','it')) {
        Assert ($cov.Equipment.VerifiedNamesByLanguage.$lang -eq 944) "manifest equipment names $lang"
        Assert ($cov.Items.VerifiedNamesByLanguage.$lang -eq 1178) "manifest item names $lang"
    }
    $eqCategories = $cov.Equipment.Categories
    Assert ($eqCategories.accessory.no_dedicated_model -eq 52) 'manifest accessory 52 no dedicated model'
    Assert (-not $eqCategories.ContainsKey('tool')) 'equipment has no tool category'
    Assert ($cov.Items.Categories.tool.no_dedicated_model -eq 234) 'manifest item tool 234 no dedicated model'

    # Preserved established mappings and traced runtime mappings.
    $preserved = @($cov.PreservedMappings)
    $rs = $preserved | Where-Object { $_.ItemId -eq 20024 }
    $rsh = $preserved | Where-Object { $_.ItemId -eq 21009 }
    Assert ($null -ne $rs -and $rs.Member -eq 'p_w024.nsbmd' -and $rs.Confidence -eq 'verified' -and $rs.SHA256 -eq 'd7877cb0d42dc721811a42718963b97be2c0fce0e8425cd0f443f25ba6f44e6c') 'Rusty Sword mapping preserved with established hash'
    Assert ($null -ne $rsh -and $rsh.Member -eq 'p_s009.nsbmd' -and $rsh.Confidence -eq 'verified' -and $rsh.SHA256 -eq '0e178132f6c99852d00b418083efd6320bd7cbf279ba001ec2cba957e8f680b6') 'Rusty Shield mapping preserved with established hash'
    Assert ($null -ne ($entitiesById['equipment:20024'].Relationships | Where-Object { $_.Type -eq 'model' -and $_.Confidence -eq 'verified' -and $_.Evidence.Record -like '*member=p_w024.nsbmd*' })) 'Rusty Sword verified field model relationship'
    Assert ($null -ne ($entitiesById['equipment:21009'].Relationships | Where-Object { $_.Type -eq 'model' -and $_.Confidence -eq 'verified' -and $_.Evidence.Record -like '*member=p_s009.nsbmd*' })) 'Rusty Shield verified field model relationship'
    Assert ($null -eq ($entitiesById['equipment:20024'].Relationships | Where-Object { $_.Type -eq 'model' -and $_.Confidence -ne 'verified' -and $_.Evidence.Record -like '*member=p_w024.nsbmd*' })) 'Rusty Sword field model is not overwritten by an inferred link'
    Assert ($null -eq ($entitiesById['equipment:21009'].Relationships | Where-Object { $_.Type -eq 'model' -and $_.Confidence -ne 'verified' -and $_.Evidence.Record -like '*member=p_s009.nsbmd*' })) 'Rusty Shield field model is not overwritten by an inferred link'
    $sharedRes = @($entitiesById['equipment:20024'].Resources | Where-Object { $_.Role -eq 'model' -and $_.Confidence -eq 'verified' })
    Assert ($sharedRes.Count -eq 1) 'Rusty Sword one verified model resource'
    $rsId = $sharedRes[0].ResourceId
    Assert (@($entitiesById['item:20024'].Resources | Where-Object { $_.ResourceId -eq $rsId }).Count -ge 1) 'model resource shared by equipment:20024 and item:20024 (many-to-many resource use)'
    Assert ($null -ne ($entitiesById['item:20024'].Relationships | Where-Object { $_.Type -eq 'equipment' -and $_.TargetEntityId -eq 'equipment:20024' -and $_.Confidence -eq 'verified' })) 'item:20024 links to equipment:20024'
    $traced = @($cov.TracedMappings)
    Assert ($traced.Count -eq 7) "traced mapping records 7, got $($traced.Count)"
    foreach ($t in $traced) {
        if ($t.ItemId -in @(12193, 13162, 16256, 15286, 17120)) {
            Assert ((@($entitiesById[('equipment:' + ([int]$t.ItemId).ToString('D5'))].Resources | Where-Object { $_.Role -in @('model','external-texture','shared-visual-asset') -and $_.Confidence -eq 'verified' }).Count) -ge 1) "runtime-traced verified resource present: $($t.ItemId)"
        }
    }
    Assert (@($entitiesById['equipment:12193'].Relationships | Where-Object { $_.Type -eq 'other' -and $_.Confidence -eq 'ambiguous' }).Count -eq 2) 'Alefgard helm shared hair assets recorded ambiguous'
    Assert (@($entitiesById['equipment:16256'].Relationships | Where-Object { $_.Type -eq 'other' -and $_.Confidence -eq 'ambiguous' }).Count -eq 1) 'Dragon warrior trousers shared body asset recorded ambiguous'

    # Gameplay record joins and null-unknown samples.
    $copper = $entitiesById['equipment:20004']
    Assert ($copper.Metadata.Category -eq 'weapon' -and $copper.Metadata.WeaponType -eq 'sword' -and $copper.Metadata.Attack -eq 7 -and $copper.Metadata.Defense -eq 0 -and $copper.Metadata.Price -eq 150) 'Copper Sword gameplay values (attack 7, price 150, sword)'
    Assert ($null -ne ($copper.Relationships | Where-Object { $_.Type -eq 'gameplay-record' -and $_.Confidence -eq 'verified' })) 'Copper Sword verified gameplay-record link'
    $leather = $entitiesById['equipment:13101']
    Assert ($leather.Metadata.Category -eq 'body' -and $leather.Metadata.Defense -eq 6 -and $leather.Metadata.Price -eq 180) 'Leather armour gameplay values (defence 6, price 180)'
    $herb = $entitiesById['item:22000']
    Assert ($herb.Metadata.Category -eq 'tool' -and $herb.Metadata.Price -eq 8 -and $null -eq $herb.Metadata.Attack -and $null -eq $herb.Metadata.Defense) 'Medicinal herb tool price 8 and null stats'
    $bowTie = $entitiesById['equipment:18011']
    Assert ($bowTie.Metadata.Category -eq 'accessory' -and $bowTie.Metadata.ModelAvailability -eq 'no-dedicated-model' -and $null -ne $bowTie.Metadata.ItemIcon) 'Accessory bow tie: no dedicated model, icon and gameplay data only'
    Assert (($bowTie.Names | Where-Object { $_.Language -eq 'fr' }).Name -eq ('n' + [string][char]0x0153 + 'ud papillon')) 'French ligature markup <oe> decoded'
    $science = $entitiesById['item:22205']
    Assert (($science.Names | Where-Object { $_.Language -eq 'en' }).Name -eq ([string][char]0x2018 + 'Bonzer Boomeranging' + [string][char]0x2019)) 'English single-quote markup <6>/<9> decoded'
    return "validated entities=$($index.Entities.Count) monsters=$monsterCount equipment=$equipCount items=$itemCount verifiedNames=$verifiedNames inferred=$inferred ambiguous=$ambiguous"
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
        $sampleField = @{ Value = 8; Type = 'u16'; Unit = 'HP'; State = 'Verified'; Provenance = @{ SourceTable = 'UNPACKED/data/data/prm/mon_btldata.nat'; Offset = '+0x5C'; InternalIdJoin = 'internalMonsterId=1'; Note = 'synthetic consumer fixture' } }
        $sampleEntity = @{ EntityId = 'monster:0001'; EntityType = 'monster'; Names = @(); Internal = @{ MonsterNumber = 1; BestiaryNumber = 1 }; Resources = @(); Relationships = @(); Metadata = @{}; MonsterData = @{ Fields = @{ maxHp = $sampleField } } }
        $index = [ordered]@{ Kind = 'dqix-semantic-index'; SchemaVersion = 1; RomSHA256 = $rom; Source = @{ Inputs = @(@{ Path = 'inventory:universal-inventory.json'; SHA256 = ('1' * 64) }) }; Entities = @($sampleEntity) }
        $indexPath = Join-Path $dir 'semantic-index.json'
        $utf8 = New-Object Text.UTF8Encoding($false)
        [IO.File]::WriteAllText($indexPath, ($index | ConvertTo-Json -Depth 10), $utf8)
        $manifest = [ordered]@{ Kind = 'dqix-semantic-index-manifest'; SchemaVersion = 1; Status = 'complete'; RomSHA256 = $rom; Output = @{ Path = 'semantic-index.json'; SHA256 = (Sha256File $indexPath); Bytes = (Get-Item -LiteralPath $indexPath).Length } }
        $manifestPath = Join-Path $dir 'semantic-index.manifest.json'
        $manifestText = $manifest | ConvertTo-Json -Depth 6
        [IO.File]::WriteAllText($manifestPath, $manifestText, $utf8)
        $loaded = [Dqix.Working.DqixSemanticIndex]::Load($ws, $rom)
        AssertGate ($loaded.IsLoaded -and $loaded.Status -ceq 'loaded') 'complete manifest loads'
        $sample = $null
        $hasSample = $loaded.TryGet('monster:0001', [ref]$sample)
        $sampleGameplay = if ($sample) { $sample.MonsterDataFields['maxHp'] } else { $null }
        AssertGate ($hasSample -and $sampleGameplay -and $sampleGameplay.Value -eq 8 -and $sampleGameplay.State -ceq 'Verified' -and $sampleGameplay.SourceTable -like '*mon_btldata.nat' -and $sampleGameplay.Offset -ceq '+0x5C' -and $sampleGameplay.InternalIdJoin -like '*internalMonsterId=1*') 'monster gameplay value and provenance parsed'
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
        $indexPath = Join-Path $temp 'semantic-index.json'
        $manifestPath = Join-Path $temp 'semantic-index.manifest.json'
        function IndexHashWithoutTimestamp([string]$path) {
            $raw = [IO.File]::ReadAllText($path, [Text.Encoding]::UTF8)
            $norm = [regex]::Replace($raw, '"GeneratedUtc"\s*:\s*"[^"]*"', '"GeneratedUtc":"X"')
            $sha = [Security.Cryptography.SHA256]::Create()
            try { return ([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($norm))) -replace '-', '').ToLowerInvariant() }
            finally { $sha.Dispose() }
        }
        $firstIndexNorm = IndexHashWithoutTimestamp $indexPath
        $firstFingerprint = (Read-Json $manifestPath).SourceFingerprint
        function Check-UnchangedOutput([string]$dir, [string]$expectedNormSha, [string]$expectedFingerprint, [string]$expectedStatus) {
            $ip = Join-Path $dir 'semantic-index.json'
            $mp = Join-Path $dir 'semantic-index.manifest.json'
            $m = Read-Json $mp
            Assert ($m.Status -eq 'complete') "manifest status complete ($expectedStatus)"
            Assert ($m.Output.SHA256 -eq (Sha256File $ip)) "manifest output sha matches index ($expectedStatus)"
            $idx = Read-Json $ip
            Assert ($idx.Entities.Count -eq 2560 -and $idx.Counts.Entities -eq 2560) "entity count unchanged ($expectedStatus)"
            Assert ((IndexHashWithoutTimestamp $ip) -eq $expectedNormSha) "index content unchanged except GeneratedUtc ($expectedStatus)"
            Assert ($m.SourceFingerprint -eq $expectedFingerprint) "source fingerprint unchanged ($expectedStatus)"
            $st = Read-Json (Join-Path $dir 'state.json')
            Assert ($st.Status -eq 'complete' -and $st.SourceFingerprint -eq $expectedFingerprint) "state complete and fingerprint matches ($expectedStatus)"
        }
        $second = & $script -Workspace $Workspace -InventoryPath $InventoryPath -Out $temp
        Assert ($second -like 'unchanged *') "second generation unchanged: $second"
        Check-UnchangedOutput $temp $firstIndexNorm $firstFingerprint 'incremental'
        # Simulate an interrupted previous run: state is complete but the manifest marker is incomplete.
        $manifestText = [IO.File]::ReadAllText($manifestPath)
        $incompleteText = $manifestText.Replace('"Status": "complete"', '"Status": "incomplete"')
        Assert ($incompleteText -ne $manifestText) 'test changed manifest status to incomplete'
        [IO.File]::WriteAllText($manifestPath, $incompleteText, (New-Object Text.UTF8Encoding($false)))
        $third = & $script -Workspace $Workspace -InventoryPath $InventoryPath -Out $temp
        Assert ($third -like 'complete *') "incomplete marker forces rebuild: $third"
        Check-UnchangedOutput $temp $firstIndexNorm $firstFingerprint 'recovery'
        Write-Output "PASS generated and validated: $result; incremental: $($second.Split(' ')[0]); recovery: rebuilt identical content except GeneratedUtc and manifest verified"
    }
} finally {
    if ($temp -and (Test-Path -LiteralPath $temp)) { Remove-Item -LiteralPath $temp -Recurse -Force }
}
