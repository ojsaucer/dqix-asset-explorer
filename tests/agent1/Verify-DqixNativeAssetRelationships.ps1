<#
.SYNOPSIS
Checks the native graphic-word item icon and equipment model relationships against real archive membership.

.DESCRIPTION
Reads the item record graphic selection word (u32 at item record +0x10 from the 0x0C record base)
from the prepared workspace itemdt_*.gp2 English members, applies GetItemGraphicNumber_020de234,
checks exact icon sprite membership in the universal inventory and ani folder, and checks p_/d_
model pair membership in chara_pc.gp2/chara_pd.gp2 (.nsbmd and .nsbtx). Then checks the generated
semantic index: the 191 previously missing icon IDs (382 links) and 181 previously no-dedicated-model
equipment IDs resolve with inferred native-rule links; before/after counts (missing icon links
384 -> 2, no-model equipment 233 -> 52); all other equipment and icon links unchanged; verified
Rusty Sword/Rusty Shield links preserved; 52 accessories and 234 tools stay model-optional; tools
22125 and 22126 stay without an icon. Read-only; no UI and no ROM change.
#>
[CmdletBinding()]
param(
    [string]$Workspace = 'C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f',
    [string]$InventoryPath = 'C:\Users\johnn\Desktop\v1-acceptance\a2-reconciliation-2026-12-15\inv-run1\universal-inventory.json',
    [string]$IndexDir = ''
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Web.Extensions
$script:checks = 0
function Assert([bool]$condition, [string]$message) {
    if (-not $condition) { throw "FAIL: $message" }
    $script:checks++
}
function Read-Json([string]$path) {
    $serializer = New-Object System.Web.Script.Serialization.JavaScriptSerializer
    $serializer.MaxJsonLength = [int]::MaxValue
    return $serializer.DeserializeObject([IO.File]::ReadAllText($path, [Text.Encoding]::UTF8))
}
function U16([byte[]]$b, [int]$o) { return [int]$b[$o] -bor ([int]$b[$o + 1] -shl 8) }
function U32([byte[]]$b, [int]$o) {
    [uint64]$v = [uint64]$b[$o] -bor ([uint64]$b[$o + 1] -shl 8) -bor ([uint64]$b[$o + 2] -shl 16) -bor ([uint64]$b[$o + 3] -shl 24)
    return [uint32]$v
}
function Read-ArchiveNames([string]$path) {
    $arc = [DqixGpcVerifier]::Read([IO.File]::ReadAllBytes($path))
    $set = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
    foreach ($m in $arc.Members) { [void]$set.Add([string]$m.Name) }
    return ,$set
}
function Read-ItemMember([string]$path, [string]$memberName) {
    $arc = [DqixGpcVerifier]::Read([IO.File]::ReadAllBytes($path))
    foreach ($m in $arc.Members) { if ($m.Name -eq $memberName) { return $m.Data } }
    throw "missing member: $path!$memberName"
}
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$ws = (Resolve-Path -LiteralPath $Workspace).Path
if (-not (Test-Path -LiteralPath $InventoryPath -PathType Leaf)) { throw "Inventory not found: $InventoryPath" }
if ([string]::IsNullOrWhiteSpace($IndexDir)) { $IndexDir = Join-Path $ws 'SEMANTIC_INDEX' }
$indexPath = Join-Path $IndexDir 'semantic-index.json'
$manifestPath = Join-Path $IndexDir 'semantic-index.manifest.json'
Assert (Test-Path -LiteralPath $indexPath -PathType Leaf) "index exists: $indexPath"
Assert (Test-Path -LiteralPath $manifestPath -PathType Leaf) "manifest exists: $manifestPath"
Add-Type -Path @((Join-Path $repo 'src\DqixDesktop\Export\DqixExportRules.cs'), (Join-Path $repo 'src\DqixDesktop\Containers\DqixGpcVerifier.cs'))

# Real archive members for the character model rigs.
$pcNames = Read-ArchiveNames (Join-Path $ws 'UNPACKED\data\data\pack_lv5\chara_pc.gp2')
$pdNames = Read-ArchiveNames (Join-Path $ws 'UNPACKED\data\data\pack_lv5\chara_pd.gp2')
Assert ($pcNames.Count -gt 1000 -and $pdNames.Count -gt 1000) 'chara_pc/chara_pd archives loaded'

# Exact icon sprite membership from the universal inventory for data/data/ani/d_*.spr and the unpacked files.
$inv = Read-Json $InventoryPath
$aniResourceIds = @{}
$inventoryHits125126 = 0
foreach ($entry in $inv.Entries) {
    $p = [string]$entry.OriginalPath
    if ($p.StartsWith('data/data/ani/d_') -and $p.EndsWith('.spr')) { $aniResourceIds[$p] = [string]$entry.ResourceId }
    if ($p -match '(?i)d_i12[56]') { $inventoryHits125126++ }
}
Assert ($aniResourceIds.Count -ge 1000) "inventory lists d_*.spr icon sprites, got $($aniResourceIds.Count)"
function Test-IconSprite([string]$relativePath) {
    if (-not $aniResourceIds.ContainsKey($relativePath)) { return $false }
    $file = Join-Path $ws ('UNPACKED\' + ($relativePath -replace '/', '\'))
    return (Test-Path -LiteralPath $file -PathType Leaf)
}

# Parse all 1,178 item records (944 equipment + 234 tools) from the real tables.
$equipTables = @(
    @{ Table = 'w'; Category = 'weapon'; OldModel = 'w'; OldIcon = 'w' },
    @{ Table = 's'; Category = 'shield'; OldModel = 's'; OldIcon = 's' },
    @{ Table = 'b'; Category = 'body'; OldModel = 'b'; OldIcon = 'b' },
    @{ Table = 'u'; Category = 'legwear'; OldModel = 'p'; OldIcon = 'p' },
    @{ Table = 'h'; Category = 'head'; OldModel = 'm'; OldIcon = 'm' },
    @{ Table = 'a'; Category = 'gloves'; OldModel = 'g'; OldIcon = 'g' },
    @{ Table = 'l'; Category = 'footwear'; OldModel = 'r'; OldIcon = 'r' },
    @{ Table = 'd'; Category = 'accessory'; OldModel = ''; OldIcon = 'c' }
)
$items = New-Object 'System.Collections.Generic.List[object]'
foreach ($t in $equipTables) {
    $path = Join-Path $ws ("UNPACKED\data\data\prm\itemdt_{0}.gp2" -f $t.Table)
    $b = Read-ItemMember $path ("itemdt_{0}_en.nat" -f $t.Table)
    $n = [int]((U32 $b 0) -band 0xFFFF)
    for ($i = 0; $i -lt $n; $i++) {
        $go = 28 + 32 * $i
        $w = U32 $b $go
        $id = U16 $b (36 + 32 * $i)
        $male = [int]($w -band 0x3FF)
        $female = [int](($w -shr 10) -band 0x3FF)
        $letter = [string][char]([int](($w -shr 20) -band 0xFF))
        $sel0 = if ($id -le 0) { 999 } elseif ($male -ne 999) { $male } else { $female }
        $sel1 = if ($id -le 0) { 999 } elseif ($female -ne 999) { $female } else { $male }
        $items.Add([pscustomobject]@{ Id = $id; IsEquipment = $true; Table = [string]$t.Table; Category = [string]$t.Category; OldModelLetter = [string]$t.OldModel; OldIconLetter = [string]$t.OldIcon; GraphicWord = $w; GraphicOffset = $go; Male = $male; Female = $female; RecLetter = $letter; Selected = $sel0; SelectedGender1 = $sel1 })
    }
}
$tb = Read-ItemMember (Join-Path $ws 'UNPACKED\data\data\prm\itemdt_t.gp2') 'itemdt_t_en.nat'
$nt = [int]((U32 $tb 0) -band 0xFFFF)
for ($i = 0; $i -lt $nt; $i++) {
    $go = 28 + 32 * $i
    $w = U32 $tb $go
    $id = U16 $tb (36 + 32 * $i)
    $male = [int]($w -band 0x3FF)
    $female = [int](($w -shr 10) -band 0x3FF)
    $letter = [string][char]([int](($w -shr 20) -band 0xFF))
    $sel0 = if ($id -le 0) { 999 } elseif ($male -ne 999) { $male } else { $female }
    $sel1 = if ($id -le 0) { 999 } elseif ($female -ne 999) { $female } else { $male }
    $items.Add([pscustomobject]@{ Id = $id; IsEquipment = $false; Table = 't'; Category = 'tool'; OldModelLetter = ''; OldIconLetter = 'i'; GraphicWord = $w; GraphicOffset = $go; Male = $male; Female = $female; RecLetter = $letter; Selected = $sel0; SelectedGender1 = $sel1 })
}
Assert ($items.Count -eq 1178) "item records parsed 1178, got $($items.Count)"
Assert (@($items | Where-Object { $_.IsEquipment }).Count -eq 944) '944 equipment records'
Assert (@($items | Where-Object { -not $_.IsEquipment }).Count -eq 234) '234 tool records'
$g0 = @($items | Where-Object { $_.Selected -ne $_.SelectedGender1 })
Assert ($g0.Count -eq 5) "gender 0/1 fallback differs on 5 records, got $($g0.Count)"
Assert ((@($items | Where-Object { $_.Id -eq 13007 }))[0].Selected -eq 7 -and (@($items | Where-Object { $_.Id -eq 13007 }))[0].SelectedGender1 -eq 8) '13007 gender 0 selects 7 and gender 1 selects 8'
# Classify before (item-id rule) and after (native graphic-word fallback for missing links) from real membership.
$facts = New-Object 'System.Collections.Generic.List[object]'
$beforeEquipIconLinked = 0; $beforeEquipIconMissing = 0; $beforeItemIconLinked = 0; $beforeItemIconMissing = 0
$afterEquipIconLinked = 0; $afterEquipIconMissing = 0; $afterItemIconLinked = 0; $afterItemIconMissing = 0
$beforeNoModel = 0; $afterNoModel = 0; $targetIconIds = @(); $targetModelIds = @(); $oldNoModelIds = @(); $missingIconToolIds = @()
foreach ($it in $items) {
    $oldIconPath = ("data/data/ani/d_{0}{1:D3}.spr" -f $it.OldIconLetter, ($it.Id % 1000))
    $newIconPath = ("data/data/ani/d_{0}{1:D3}.spr" -f $it.RecLetter, $it.Selected)
    $oldIconPresent = Test-IconSprite $oldIconPath
    $newIconPresent = Test-IconSprite $newIconPath
    $oldField = ''; $oldMenu = ''
    if ($it.IsEquipment -and $it.OldModelLetter -ne '') {
        $oldBase = ("{0}{1:D3}" -f $it.OldModelLetter, ($it.Id % 1000))
        if ($pcNames.Contains("p_$oldBase.nsbmd")) { $oldField = "p_$oldBase.nsbmd" }
        if ($pdNames.Contains("d_$oldBase.nsbmd")) { $oldMenu = "d_$oldBase.nsbmd" }
    }
    $oldLinkedModel = ($oldField -ne '') -or ($oldMenu -ne '')
    $newBase = ("{0}{1:D3}" -f $it.RecLetter, $it.Selected)
    $newPB = $pcNames.Contains("p_$newBase.nsbmd"); $newPT = $pcNames.Contains("p_$newBase.nsbtx")
    $newDB = $pdNames.Contains("d_$newBase.nsbmd"); $newDT = $pdNames.Contains("d_$newBase.nsbtx")
    $newPair = ($newPB -or $newPT) -and ($newDB -or $newDT)
    $targetIcon = (-not $oldIconPresent) -and $newIconPresent
    $targetModel = $it.IsEquipment -and (-not $oldLinkedModel) -and $newPair
    if ($targetIcon) { $targetIconIds += $it.Id; Assert $it.IsEquipment "missing icon target is equipment: $($it.Id)" }
    if ($it.IsEquipment) {
        if ($oldLinkedModel) { $oldNoModelIds += $it.Id } elseif ($newPair) { $targetModelIds += $it.Id } else { $oldNoModelIds += $it.Id }
        if ($oldIconPresent) { $beforeEquipIconLinked++ } else { $beforeEquipIconMissing++ }
        if ($oldIconPresent -or $targetIcon) { $afterEquipIconLinked++ } else { $afterEquipIconMissing++ }
        if ($oldLinkedModel) { $beforeNoModel++ }
        if ((-not $oldLinkedModel) -and (-not $newPair)) { $afterNoModel++ }
    } else {
        if ($oldIconPresent) { $beforeItemIconLinked++ } else { $beforeItemIconMissing++; $missingIconToolIds += $it.Id }
        if ($oldIconPresent -or $targetIcon) { $afterItemIconLinked++ } else { $afterItemIconMissing++ }
    }
    if ($it.IsEquipment -and $oldIconPresent) { $beforeItemIconLinked++; $beforeItemIconMissing = 1178 - $beforeItemIconLinked }
    if ($it.IsEquipment -and ($oldIconPresent -or $targetIcon)) { $afterItemIconLinked++ }
    $facts.Add([pscustomobject]@{ Item = $it; OldIconPath = $oldIconPath; NewIconPath = $newIconPath; OldIconPresent = $oldIconPresent; NewIconPresent = $newIconPresent; OldField = $oldField; OldMenu = $oldMenu; OldLinkedModel = $oldLinkedModel; NewBase = $newBase; NewPB = $newPB; NewPT = $newPT; NewDB = $newDB; NewDT = $newDT; NewPair = $newPair; TargetIcon = $targetIcon; TargetModel = $targetModel })
}
$beforeItemIconLinked = @($facts | Where-Object { $_.OldIconPresent }).Count
$beforeItemIconMissing = 1178 - $beforeItemIconLinked
$beforeEquipIconLinked = @($facts | Where-Object { $_.Item.IsEquipment -and $_.OldIconPresent }).Count
$beforeEquipIconMissing = 944 - $beforeEquipIconLinked
$afterItemIconLinked = @($facts | Where-Object { $_.OldIconPresent -or $_.TargetIcon -or ((-not $_.Item.IsEquipment) -and $_.NewIconPresent) }).Count
$afterItemIconMissing = 1178 - $afterItemIconLinked
$afterEquipIconLinked = @($facts | Where-Object { $_.Item.IsEquipment -and ($_.OldIconPresent -or $_.TargetIcon) }).Count
$afterEquipIconMissing = 944 - $afterEquipIconLinked
$beforeNoModel = @($facts | Where-Object { $_.Item.IsEquipment -and (-not $_.OldLinkedModel) }).Count
$afterNoModel = @($facts | Where-Object { $_.Item.IsEquipment -and (-not $_.OldLinkedModel) -and (-not $_.NewPair) }).Count
Assert ($beforeEquipIconLinked -eq 753 -and $beforeEquipIconMissing -eq 191) "before equipment icons 753 linked / 191 missing, got $beforeEquipIconLinked/$beforeEquipIconMissing"
Assert ($beforeItemIconLinked -eq 985 -and $beforeItemIconMissing -eq 193) "before item icons 985 linked / 193 missing, got $beforeItemIconLinked/$beforeItemIconMissing"
Assert ((($beforeEquipIconMissing + $beforeItemIconMissing)) -eq 384) 'before missing icon links total 384'
Assert ($targetIconIds.Count -eq 191) "191 missing icon IDs resolve by the native rule, got $($targetIconIds.Count)"
Assert ($afterEquipIconLinked -eq 944 -and $afterEquipIconMissing -eq 0) "after equipment icons 944 linked / 0 missing, got $afterEquipIconLinked/$afterEquipIconMissing"
Assert ($afterItemIconLinked -eq 1176 -and $afterItemIconMissing -eq 2) "after item icons 1176 linked / 2 missing, got $afterItemIconLinked/$afterItemIconMissing"
Assert ((($afterEquipIconMissing + $afterItemIconMissing)) -eq 2) 'after missing icon links total 2'
Assert ((@($missingIconToolIds | Sort-Object) -join ',') -eq '22125,22126') "only tools 22125 and 22126 miss icons, got $($missingIconToolIds -join ',')"
Assert ($beforeNoModel -eq 233 -and $afterNoModel -eq 52) "no-model equipment 233 -> 52, got $beforeNoModel -> $afterNoModel"
Assert ($targetModelIds.Count -eq 181) "181 no-model equipment IDs resolve by the native rule, got $($targetModelIds.Count)"
$remainingNoModel = @($facts | Where-Object { $_.Item.IsEquipment -and (-not $_.OldLinkedModel) -and (-not $_.NewPair) })
Assert ($remainingNoModel.Count -eq 52) '52 equipment stay without a model'
foreach ($f in $remainingNoModel) { Assert ($f.Item.Category -eq 'accessory' -and $f.Item.RecLetter -eq 'c' -and (-not $f.OldLinkedModel) -and (-not $f.NewPB) -and (-not $f.NewPT) -and (-not $f.NewDB) -and (-not $f.NewDT)) "accessory letter c has no p_c/d_c member: $($f.Item.Id)" }
$t151 = @($facts | Where-Object { $_.TargetModel -and $_.NewPB -and $_.NewDB }).Count
$t30 = @($facts | Where-Object { $_.TargetModel -and (-not $_.NewPB) -and $_.NewPT -and $_.NewDB }).Count
Assert ($t151 -eq 151 -and $t30 -eq 30 -and ($t151 + $t30) -eq 181) "181 model targets: 151 p_/d_ .nsbmd pairs and 30 p_ .nsbtx + d_ .nsbmd pairs, got $t151/$t30"
Assert (@($facts | Where-Object { $_.NewIconPresent }).Count -eq 1176) '1176 native-rule icon members exist in the inventory and ani folder'

# Load the generated index and check every entity against the expected links.
$index = Read-Json $indexPath
$manifest = Read-Json $manifestPath
Assert ($index.Generator -eq 'DqixSemanticIndexGenerator/1.4' -and $index.SchemaVersion -eq 1) 'generator 1.4 schema 1'
Assert ($manifest.Status -eq 'complete' -and $manifest.Kind -eq 'dqix-semantic-index-manifest') 'manifest complete'
Assert ($index.Entities.Count -eq 2560 -and [int]$index.Counts.Entities -eq 2560) '2560 entities'
$byId = @{}
foreach ($e in $index.Entities) { $byId[[string]$e.EntityId] = $e }
Assert (@($index.Entities | Where-Object { $_.EntityType -eq 'equipment' }).Count -eq 944) '944 equipment entities'
Assert (@($index.Entities | Where-Object { $_.EntityType -eq 'item' }).Count -eq 1178) '1178 item entities'
Assert (@($index.Entities | Where-Object { $_.EntityType -eq 'monster' }).Count -eq 438) '438 monster entities unchanged'
$verifiedModels = @{}
foreach ($k in @('20024|p_w024.nsbmd', '21009|p_s009.nsbmd', '12193|p_m193.nsbmd', '13162|p_b162.nsbmd', '16256|p_p256.nsbmd')) { $verifiedModels[$k] = $true }
function Get-ModelRels($entity) {
    $list = @()
    foreach ($r in $entity.Relationships) {
        if ($r.Type -ne 'model') { continue }
        $m = [regex]::Match([string]$r.Evidence.Record, 'member=([^;]+)')
        Assert ($m.Success) "model relationship names a member: $($entity.EntityId)"
        $list += [pscustomobject]@{ Member = $m.Groups[1].Value; Confidence = [string]$r.Confidence; Record = [string]$r.Evidence.Record; Note = [string]$r.Evidence.Note }
    }
    return $list
}
$nativeIconEntityLinks = 0; $oldIconEntityLinks = 0; $missingIconEntityLinks = 0
$targetModelChecked = 0; $targetIconChecked = 0; $modelInferredLinks = 0; $modelVerifiedLinks = 0
foreach ($f in $facts) {
    $it = $f.Item
    $eids = @()
    if ($it.IsEquipment) { $eids += ('equipment:' + $it.Id.ToString('D5')) }
    $eids += ('item:' + $it.Id.ToString('D5'))
    $expectedMembers = @()
    if ($it.IsEquipment) {
        if ($f.TargetModel) {
            if ($f.NewPB) { $expectedMembers += ("p_$($f.NewBase).nsbmd") }
            if ($f.NewDB) { $expectedMembers += ("d_$($f.NewBase).nsbmd") }
        } else {
            if ($f.OldField -ne '') { $expectedMembers += $f.OldField }
            if ($f.OldMenu -ne '') { $expectedMembers += $f.OldMenu }
        }
    }
    foreach ($eid in $eids) {
        $e = $byId[$eid]
        Assert ($null -ne $e) "entity exists: $eid"
        $rels = @(Get-ModelRels $e)
        $actual = @($rels | ForEach-Object { $_.Member } | Sort-Object)
        $expected = @($expectedMembers | Sort-Object)
        Assert (($actual -join ',') -eq ($expected -join ',')) "model links unchanged or resolved as expected: $eid expected [$($expected -join ',')] got [$($actual -join ',')]"
        foreach ($rel in $rels) {
            if ($rel.Confidence -eq 'verified') { $modelVerifiedLinks++ } else { $modelInferredLinks++ }
            if ($f.TargetModel) {
                Assert ($rel.Confidence -eq 'inferred') "new native-rule model link is inferred, not verified: $eid $($rel.Member)"
                Assert ($rel.Record -like '*nativeRule=GetItemGraphicNumber_020de234*' -and $rel.Record -like '*graphicWord=0x*' -and $rel.Note -like '*native*' -and $rel.Note -like '*not traced*') "native-rule model evidence: $eid $($rel.Member)"
            } else {
                $wantConf = if ($verifiedModels.ContainsKey("$($it.Id)|$($rel.Member)")) { 'verified' } else { 'inferred' }
                Assert ($rel.Confidence -eq $wantConf) "existing model link confidence unchanged: $eid $($rel.Member) expected $wantConf"
            }
        }
        if ($it.IsEquipment) {
            $ms = $e.Metadata.ModelSelection
            if ($f.TargetModel) { Assert ($ms.ModelResolutionRule -eq 'native-graphic-word') "target model rule labelled native-graphic-word: $eid" }
            elseif ($expectedMembers.Count -gt 0) { Assert ($ms.ModelResolutionRule -eq 'own-number') "existing model rule stays own-number: $eid" }
            else { Assert ($null -eq $ms.ModelResolutionRule) "accessory model rule null: $eid" }
            if ($f.TargetModel) {
                $tech = if ($f.NewPB) { "p_$($f.NewBase).nsbmd" } else { "d_$($f.NewBase).nsbmd" }
                Assert ($e.Metadata.TechnicalFilename -eq $tech -and $e.Metadata.TechnicalFilenameConfidence -eq 'inferred' -and $e.Metadata.TechnicalFilenameStatus -eq 'inferred') "native model TechnicalFilename inferred: $eid"
                if ($f.NewPB) { Assert ($null -ne $e.Metadata.ModelVariants.Field -and $e.Metadata.ModelVariants.Field.Member -eq "p_$($f.NewBase).nsbmd" -and $e.Metadata.ModelVariants.Field.Confidence -eq 'inferred') "field model variant inferred: $eid" }
                else { Assert ($null -eq $e.Metadata.ModelVariants.Field) "no field bmd variant for p_ nsbtx member: $eid" }
                if ($f.NewDB) { Assert ($null -ne $e.Metadata.ModelVariants.Menu -and $e.Metadata.ModelVariants.Menu.Member -eq "d_$($f.NewBase).nsbmd" -and $e.Metadata.ModelVariants.Menu.Confidence -eq 'inferred') "menu model variant inferred: $eid" }
                if ((-not $f.NewPB) -and $f.NewPT) {
                    $extName = "p_$($f.NewBase).nsbtx"
                    Assert (@($e.Resources | Where-Object { $_.Role -eq 'external-texture' -and $_.Confidence -eq 'inferred' -and $_.Evidence.Record -like "*member=$extName*" -and $_.Evidence.Record -like '*GetItemGraphicNumber_020de234*' }).Count -eq 1) "native p_ nsbtx external texture linked: $eid"
                    Assert (@($e.Relationships | Where-Object { $_.Type -eq 'texture' -and $_.Confidence -eq 'inferred' -and $_.Evidence.Record -like "*member=$extName*" -and $_.Evidence.Record -like '*GetItemGraphicNumber_020de234*' }).Count -eq 1) "native p_ nsbtx texture relationship: $eid"
                    if ($it.Category -eq 'gloves' -or $it.Category -eq 'footwear') {
                        Assert (@($e.Metadata.SharedVisualAssets | Where-Object { $_.Member -eq $extName -and $_.Kind -eq 'shared-rig-texture' -and $_.Confidence -eq 'inferred' }).Count -eq 1) "native shared-rig texture evidence: $eid"
                    }
                }
            }
        }
        $iconRels = @($e.Relationships | Where-Object { $_.Type -eq 'icon' })
        if ($f.TargetIcon) {
            $newMember = "d_$($it.RecLetter)$('{0:D3}' -f $it.Selected).spr"
            $aniId = [string]$aniResourceIds[$f.NewIconPath]
            Assert ($null -ne $e.Metadata.ItemIcon -and $e.Metadata.ItemIcon.Member -eq $newMember -and $e.Metadata.ItemIcon.Confidence -eq 'inferred' -and $e.Metadata.ItemIcon.ResourceId -eq $aniId) "native icon ItemIcon inferred and exact inventory resource: $eid"
            Assert ($iconRels.Count -eq 1 -and $iconRels[0].Confidence -eq 'inferred' -and $iconRels[0].TargetResourceId -eq $aniId) "native icon relationship inferred to inventory resource: $eid"
            Assert ($iconRels[0].Evidence.Record -like '*nativeRule=GetItemGraphicNumber_020de234*' -and $iconRels[0].Evidence.Record -like '*graphicWord=0x*' -and $iconRels[0].Evidence.Note -like '*native GetItemGraphicNumber_020de234*' -and $iconRels[0].Evidence.Note -like '*inferred from native rule*') "native icon evidence: $eid"
            Assert (@($e.Resources | Where-Object { $_.Role -eq 'icon' -and $_.ResourceId -eq $aniId -and $_.Evidence.Record -like '*nativeRule=GetItemGraphicNumber_020de234*' }).Count -eq 1) "native icon resource evidence: $eid"
            $nativeIconEntityLinks++
        } elseif ($f.OldIconPresent) {
            $oldMember = "d_$($it.OldIconLetter)$('{0:D3}' -f ($it.Id % 1000)).spr"
            $aniId = [string]$aniResourceIds[$f.OldIconPath]
            Assert ($null -ne $e.Metadata.ItemIcon -and $e.Metadata.ItemIcon.Member -eq $oldMember -and $e.Metadata.ItemIcon.Confidence -eq 'inferred' -and $e.Metadata.ItemIcon.ResourceId -eq $aniId) "existing icon link unchanged: $eid"
            Assert ($iconRels.Count -eq 1 -and $iconRels[0].Confidence -eq 'inferred' -and $iconRels[0].TargetResourceId -eq $aniId) "existing icon relationship unchanged: $eid"
            Assert ($iconRels[0].Evidence.Record -notlike '*nativeRule=GetItemGraphicNumber_020de234*' -and $iconRels[0].Evidence.Note -notlike '*native GetItemGraphicNumber_020de234*') "existing icon evidence not rewritten: $eid"
            $oldIconEntityLinks++
        } else {
            $absentMember = "d_$($it.RecLetter)$('{0:D3}' -f $it.Selected).spr"
            Assert ($null -eq $e.Metadata.ItemIcon -and $iconRels.Count -eq 0) "missing icon stays unresolved without a link: $eid"
            Assert (@($e.Resources | Where-Object { $_.Role -eq 'icon' }).Count -eq 0) "missing icon has no icon resource: $eid"
            Assert (@($e.Metadata.UnresolvedRelationships | Where-Object { $_ -like "icon: no sprite member for item id $($it.Id)*" -and $_ -like "*$absentMember*" -and $_ -like '*absent from the ani archive*' }).Count -eq 1) "missing icon records the absent native member: $eid"
            Assert (-not (Test-IconSprite $f.NewIconPath) -and -not $aniResourceIds.ContainsKey($f.NewIconPath)) "absent icon member not in inventory or disk: $absentMember"
            $missingIconEntityLinks++
        }
    }
    if ($f.TargetModel) { $targetModelChecked++ }
    if ($f.TargetIcon) { $targetIconChecked++ }
}
Assert ($targetIconChecked -eq 191 -and $nativeIconEntityLinks -eq 382) "191 icon IDs resolved to 382 inferred links, got $targetIconChecked/$nativeIconEntityLinks"
Assert ($oldIconEntityLinks -eq 1738) "1738 existing icon links stay unchanged, got $oldIconEntityLinks"
Assert ($missingIconEntityLinks -eq 2) "2 tool icon links stay missing, got $missingIconEntityLinks"
Assert ($targetModelChecked -eq 181) "181 model IDs checked, got $targetModelChecked"
Assert ($modelInferredLinks -eq 3200 -and $modelVerifiedLinks -eq 10) "model relationships inferred 3200 and verified 10 across both entity sets, got $modelInferredLinks/$modelVerifiedLinks"
$classes = @{}
foreach ($e in $index.Entities) { if ($e.EntityType -eq 'equipment') { $k = [string]$e.Metadata.ModelAvailability; if (-not $classes.ContainsKey($k)) { $classes[$k] = 0 }; $classes[$k]++ } }
Assert ($classes['verified'] -eq 5 -and $classes['inferred'] -eq 887 -and $classes['no-dedicated-model'] -eq 52) 'equipment model classes after 5/887/52'
$itemClasses = @{}
foreach ($e in $index.Entities) { if ($e.EntityType -eq 'item') { $k = [string]$e.Metadata.ModelAvailability; if (-not $itemClasses.ContainsKey($k)) { $itemClasses[$k] = 0 }; $itemClasses[$k]++ } }
Assert ($itemClasses['verified'] -eq 5 -and $itemClasses['inferred'] -eq 887 -and $itemClasses['no-dedicated-model'] -eq 286) 'item model classes after 5/887/286'
# Shared model group evidence computed from the linked model members.
$modelUsers = @{}
foreach ($e in $index.Entities) {
    if ($e.EntityType -ne 'equipment') { continue }
    $idNum = [int]([string]$e.EntityId).Split(':')[1]
    foreach ($r in $e.Relationships) {
        if ($r.Type -ne 'model') { continue }
        $m = [regex]::Match([string]$r.Evidence.Record, 'member=([^;]+)').Groups[1].Value
        if (-not $modelUsers.ContainsKey($m)) { $modelUsers[$m] = New-Object 'System.Collections.Generic.List[int]' }
        if (-not $modelUsers[$m].Contains($idNum)) { $modelUsers[$m].Add($idNum) }
    }
}
$withGroup = 0; $withoutGroup = 0
foreach ($e in $index.Entities) {
    if ($e.EntityType -ne 'equipment') { continue }
    $idNum = [int]([string]$e.EntityId).Split(':')[1]
    $sharedMembers = @(); $others = New-Object 'System.Collections.Generic.HashSet[int]'
    foreach ($r in $e.Relationships) {
        if ($r.Type -ne 'model') { continue }
        $m = [regex]::Match([string]$r.Evidence.Record, 'member=([^;]+)').Groups[1].Value
        if ($modelUsers[$m].Count -gt 1) {
            $sharedMembers += $m
            foreach ($u in $modelUsers[$m]) { if ($u -ne $idNum) { [void]$others.Add($u) } }
        }
    }
    if ($sharedMembers.Count -gt 0) {
        $expectedGroup = (@($sharedMembers | Sort-Object -Unique) -join '+')
        $expectedOthers = (@($others | Sort-Object) -join ',')
        Assert ($e.Metadata.SharedModelGroup -eq $expectedGroup -and $e.Metadata.SharedModelGroupConfidence -eq 'inferred' -and (@($e.Metadata.SharedModelItemIds) -join ',') -eq $expectedOthers) "shared model group evidence matches linked members: $($e.EntityId) expected $expectedGroup / $expectedOthers"
        $withGroup++
    } else {
        Assert ($null -eq $e.Metadata.SharedModelGroup -and $null -eq $e.Metadata.SharedModelGroupConfidence -and @($e.Metadata.SharedModelItemIds).Count -eq 0) "no shared model group without shared member: $($e.EntityId)"
        $withoutGroup++
    }
}
Assert ($withGroup -eq 305 -and $withoutGroup -eq 639) "shared model groups 305 with / 639 without, got $withGroup/$withoutGroup"
$g1 = $byId['equipment:12170']
Assert ($g1.Metadata.SharedModelGroup -eq 'd_m188.nsbmd+p_m188.nsbmd' -and (@($g1.Metadata.SharedModelItemIds) -join ',') -eq '12188,12189') 'shared group sample 12170'
$g2 = $byId['equipment:15014']
Assert ($g2.Metadata.SharedModelGroup -eq 'd_g013.nsbmd' -and (@($g2.Metadata.SharedModelItemIds) -join ',') -eq '15013,15015') 'shared group sample 15014'
$g3 = $byId['equipment:13021']
Assert ($g3.Metadata.SharedModelGroup -eq 'd_b021.nsbmd+p_b021.nsbmd' -and (@($g3.Metadata.SharedModelItemIds) -join ',') -eq '13022,13023') 'shared group sample 13021'

# Accessories (52) stay model-optional with metadata, resources, icons and export options intact.
$accessoryCount = 0
foreach ($e in $index.Entities) {
    if ($e.EntityType -ne 'equipment' -or $e.Metadata.Category -ne 'accessory') { continue }
    $accessoryCount++
    Assert ($e.Metadata.ModelAvailability -eq 'no-dedicated-model' -and @($e.Relationships | Where-Object { $_.Type -eq 'model' }).Count -eq 0) "accessory stays model-optional: $($e.EntityId)"
    Assert ($e.Metadata.TechnicalFilenameStatus -eq 'unresolved' -and $null -eq $e.Metadata.TechnicalFilename) "accessory model unresolved metadata: $($e.EntityId)"
    Assert ($null -ne $e.Metadata.ItemIcon -and @($e.Relationships | Where-Object { $_.Type -eq 'icon' -and $_.Confidence -eq 'inferred' }).Count -eq 1) "accessory keeps icon: $($e.EntityId)"
    Assert (@($e.Metadata.UnresolvedRelationships | Where-Object { $_ -like 'model: accessory category has no model family*' -and $_ -like '*record letter c checked*' }).Count -eq 1) "accessory records no model family: $($e.EntityId)"
}
Assert ($accessoryCount -eq 52) "52 accessories checked, got $accessoryCount"
# Tools (234) stay model-optional; 232 keep icons and 2 are absent from the archive.
$toolCount = 0; $toolIcons = 0
foreach ($e in $index.Entities) {
    if ($e.EntityType -ne 'item' -or $e.Metadata.Category -ne 'tool') { continue }
    $toolCount++
    Assert ($e.Metadata.ModelAvailability -eq 'no-dedicated-model' -and @($e.Relationships | Where-Object { $_.Type -eq 'model' }).Count -eq 0) "tool stays model-optional: $($e.EntityId)"
    Assert (@($e.Metadata.UnresolvedRelationships | Where-Object { $_ -like 'model: tool category has no 3D model family*' -and $_ -like '*no p_i/d_i members*' }).Count -eq 1) "tool records no model family: $($e.EntityId)"
    Assert (@($e.Names).Count -eq 5 -and @($e.Resources | Where-Object { $_.Role -eq 'name-table' }).Count -eq 5 -and @($e.Resources | Where-Object { $_.Role -eq 'item-table' }).Count -eq 5) "tool names and table resources intact: $($e.EntityId)"
    Assert ($e.Metadata.ContainsKey('ExportSupport') -and $e.Metadata.ContainsKey('RenderingSupport')) "tool export/rendering metadata present: $($e.EntityId)"
    if ($null -ne $e.Metadata.ItemIcon) { $toolIcons++ }
}
Assert ($toolCount -eq 234 -and $toolIcons -eq 232) "234 tools checked with 232 icons, got $toolCount/$toolIcons"
# Every equipment entity keeps 5 names, 5 name-table resources and 5 equipment-table resources.
foreach ($e in $index.Entities) {
    if ($e.EntityType -ne 'equipment') { continue }
    Assert (@($e.Names).Count -eq 5 -and @($e.Resources | Where-Object { $_.Role -eq 'name-table' }).Count -eq 5 -and @($e.Resources | Where-Object { $_.Role -eq 'equipment-table' }).Count -eq 5) "equipment names and table resources intact: $($e.EntityId)"
    Assert ($e.Metadata.ContainsKey('ExportSupport') -and $e.Metadata.ContainsKey('RenderingSupport')) "equipment export/rendering metadata present: $($e.EntityId)"
}

# The two absent tool icons: the native rule selects d_i125.spr and d_i126.spr and neither exists anywhere.
foreach ($missing in @(@(22125, 'd_i125.spr'), @(22126, 'd_i126.spr'))) {
    $f = @($facts | Where-Object { $_.Item.Id -eq $missing[0] })[0]
    Assert ($f.Item.Category -eq 'tool' -and $f.Item.RecLetter -eq 'i' -and $f.NewIconPath -eq "data/data/ani/$($missing[1])") "absent icon is the native member $( $missing[1] )"
    Assert (-not $aniResourceIds.ContainsKey($f.NewIconPath) -and -not (Test-IconSprite $f.NewIconPath)) "$( $missing[1] ) absent from inventory and disk"
}
Assert ($inventoryHits125126 -eq 0) 'no inventory entry mentions d_i125 or d_i126'
$toolSprites = @($aniResourceIds.Keys | Where-Object { $_ -match '/d_i\d{3}\.spr$' })
Assert ($toolSprites.Count -eq 240) "240 d_i tool sprites exist, got $($toolSprites.Count)"

# Verified links stay separate and unchanged.
foreach ($pair in @(@('equipment:20024', 'p_w024.nsbmd', 'd7877cb0d42dc721811a42718963b97be2c0fce0e8425cd0f443f25ba6f44e6c'), @('equipment:21009', 'p_s009.nsbmd', '0e178132f6c99852d00b418083efd6320bd7cbf279ba001ec2cba957e8f680b6'))) {
    foreach ($eid in @($pair[0], ($pair[0] -replace '^equipment:', 'item:'))) {
        $e = $byId[$eid]
        Assert (@($e.Relationships | Where-Object { $_.Type -eq 'model' -and $_.Confidence -eq 'verified' -and $_.Evidence.Record -like "*member=$($pair[1])*" -and $_.Evidence.Record -like "*sha256=$($pair[2])*" }).Count -eq 1) "Rusty verified model preserved: $eid $($pair[1])"
    }
}
foreach ($pair in @(@('12193', 'p_m193.nsbmd'), @('13162', 'p_b162.nsbmd'), @('16256', 'p_p256.nsbmd'))) {
    foreach ($eid in @("equipment:$($pair[0])", "item:$($pair[0])")) {
        $e = $byId[$eid]
        Assert (@($e.Relationships | Where-Object { $_.Type -eq 'model' -and $_.Confidence -eq 'verified' -and $_.Evidence.Record -like "*member=$($pair[1])*" }).Count -eq 1) "traced verified model preserved: $eid $($pair[1])"
    }
}
foreach ($pair in @(@('equipment:15286', 'p_g286.nsbtx'), @('equipment:17120', 'p_r120.nsbtx'))) {
    foreach ($eid in @($pair[0], ($pair[0] -replace '^equipment:', 'item:'))) {
        $e = $byId[$eid]
        Assert (@($e.Resources | Where-Object { $_.Role -eq 'external-texture' -and $_.Confidence -eq 'verified' -and $_.RelativePath -like "*!$($pair[1])" }).Count -eq 1) "verified external texture preserved: $eid $($pair[1])"
    }
}
Assert (@($index.Entities | ForEach-Object { $_.Relationships } | Where-Object { $_.Confidence -eq 'ambiguous' }).Count -eq 6) '6 ambiguous relationship rows preserved'

# Manifest before/after counts and remaining gaps.
$cov = $manifest.EquipmentItemCoverage
Assert ($null -ne $cov -and $manifest.Status -eq 'complete' -and $manifest.Generator -eq 'DqixSemanticIndexGenerator/1.4') 'manifest complete generator 1.4'
Assert ($manifest.Output.SHA256.ToLowerInvariant() -eq (Get-FileHash -LiteralPath $indexPath -Algorithm SHA256).Hash.ToLowerInvariant()) 'manifest output hash matches semantic-index.json'
Assert ($cov.Equipment.Definitions -eq 944 -and $cov.Items.Definitions -eq 1178) 'manifest coverage definitions 944/1178'
Assert ($cov.Equipment.ModelClasses.verified -eq 5 -and $cov.Equipment.ModelClasses.inferred -eq 887 -and $cov.Equipment.ModelClasses.no_dedicated_model -eq 52) 'manifest equipment model classes 5/887/52'
Assert ($cov.Items.ModelClasses.verified -eq 5 -and $cov.Items.ModelClasses.inferred -eq 887 -and $cov.Items.ModelClasses.no_dedicated_model -eq 286) 'manifest item model classes 5/887/286'
Assert ($cov.Equipment.IconLinked -eq 944 -and $cov.Equipment.IconMissing -eq 0 -and $cov.Items.IconLinked -eq 1176 -and $cov.Items.IconMissing -eq 2) 'manifest icon coverage 944/0 and 1176/2'
Assert ($cov.Equipment.SharedVisualAssetLinks -eq 182 -and $cov.Items.SharedVisualAssetLinks -eq 182) 'manifest shared visual asset links 182 per set'
Assert ($cov.Equipment.UnresolvedCount -eq 52 -and $cov.Items.UnresolvedCount -eq 286 -and @($cov.Unresolved).Count -eq 286) 'manifest unresolved entities 52/286 and list 286'
$s6 = $cov.Section6Metadata
Assert ($null -ne $s6 -and $s6.SharedModelGroups.EquipmentWithGroup -eq 305 -and $s6.SharedModelGroups.EquipmentWithoutGroup -eq 639) 'manifest shared model groups 305/639'
$bf = $s6.BeforeAfter.Before; $af = $s6.BeforeAfter.After
Assert ($bf.EquipmentIconLinked -eq 753 -and $bf.EquipmentIconMissing -eq 191 -and $bf.ItemIconLinked -eq 985 -and $bf.ItemIconMissing -eq 193) 'manifest before icons 753/191 and 985/193'
Assert ($bf.EquipmentOwnNumberModelMissing -eq 233 -and $bf.EquipmentNoDedicatedModel -eq 233) 'manifest before no-model equipment 233'
Assert ($af.Generator -eq 'DqixSemanticIndexGenerator/1.4' -and $af.EquipmentIconLinked -eq 944 -and $af.EquipmentIconMissing -eq 0 -and $af.ItemIconLinked -eq 1176 -and $af.ItemIconMissing -eq 2) 'manifest after icons 944/0 and 1176/2'
Assert ($af.EquipmentOwnNumberModelMissing -eq 52 -and $af.EquipmentNoDedicatedModel -eq 52) 'manifest after no-model equipment 52'
Assert ($af.EquipmentUnresolvedEntities -eq 52 -and $af.ItemUnresolvedEntities -eq 286 -and $af.SharedModelGroupsWithGroup -eq 305 -and $af.TextureMaterialBindingParseFailures -eq 0) 'manifest after unresolved 52/286, groups 305, texture failures 0'
Assert ($af.TechnicalFilenameVerified -eq 5 -and $af.TechnicalFilenameInferred -eq 887 -and $af.TechnicalFilenameUnresolved -eq 52) 'manifest after TechnicalFilename 5/887/52'
$gaps = $s6.Gaps
Assert ($gaps.OwnNumberModelMissing -eq 52 -and $gaps.EquipmentIconsMissing -eq 0 -and $gaps.ItemIconsMissing -eq 2 -and $gaps.EquipmentUnresolvedEntities -eq 52 -and $gaps.ItemUnresolvedEntities -eq 286) 'manifest gaps 52 / 0 / 2 / 52 / 286'

Write-Output "PASS: $checks native asset relationship checks on $IndexDir (icon links 384 -> 2; no-model equipment 233 -> 52; 191 icon IDs / 382 links; 181 model IDs)"
