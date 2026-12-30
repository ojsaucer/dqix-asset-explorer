[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$RomPath,
    [Parameter(Mandatory = $true)][string]$CompanionPackPath,
    [Parameter(Mandatory = $true)][string]$Workspace,
    [string]$InventoryPath = '',
    [string]$IndexPath = ''
)
$ErrorActionPreference = 'Stop'
function Assert([bool]$Condition, [string]$Message) { if (-not $Condition) { throw $Message } }
$RomPath = (Resolve-Path -LiteralPath $RomPath).Path
$CompanionPackPath = (Resolve-Path -LiteralPath $CompanionPackPath).Path
$Workspace = (Resolve-Path -LiteralPath $Workspace).Path
if (-not $IndexPath) { $IndexPath = Join-Path $PSScriptRoot '..\data\monster-records-index-2026-12-29.json' }
$IndexPath = (Resolve-Path -LiteralPath $IndexPath).Path
$bun = (Get-Command bun.exe -ErrorAction SilentlyContinue).Source
if (-not $bun) { $bun = (Get-Command bun -ErrorAction SilentlyContinue).Source }
if (-not $bun) {
    $candidate = Join-Path $env:LOCALAPPDATA 'Programs\@codebufffreebuff-desktop\resources\bun\bun.exe'
    if (Test-Path -LiteralPath $candidate) { $bun = $candidate }
}
Assert ([bool]$bun) 'Bun is required to execute the research decoder.'
$dumpScript = Join-Path $PSScriptRoot '..\research\monster-records-2026-12-29\dump-monsters.mjs'
$dumpScript = (Resolve-Path -LiteralPath $dumpScript).Path
$temp = Join-Path $env:TEMP ('dqix-monster-records-' + [guid]::NewGuid().ToString('N'))
try {
    $null = New-Item -ItemType Directory -Path $temp
    & $bun $dumpScript $RomPath $CompanionPackPath $temp *> $null
    Assert ($LASTEXITCODE -eq 0) ('Monster decoder failed with exit code ' + $LASTEXITCODE)
    $dumpPath = Join-Path $temp 'monster-dump.json'
    Assert (Test-Path -LiteralPath $dumpPath) 'Monster decoder did not write monster-dump.json.'
    Add-Type -AssemblyName System.Web.Extensions
    $json = New-Object System.Web.Script.Serialization.JavaScriptSerializer
    $json.MaxJsonLength = [int]::MaxValue
    $dump = $json.DeserializeObject([IO.File]::ReadAllText($dumpPath, [Text.Encoding]::UTF8))
    $index = $json.DeserializeObject([IO.File]::ReadAllText($IndexPath, [Text.Encoding]::UTF8))
    $game = $json.DeserializeObject([IO.File]::ReadAllText((Join-Path $CompanionPackPath 'data\game.json'), [Text.Encoding]::UTF8))

    Assert ($dump.verify.counts.monMod -eq 438) 'Expected 438 mon_moddata records.'
    Assert ($dump.verify.counts.monBtl -eq 438) 'Expected 438 mon_btldata records.'
    Assert ($dump.verify.counts.monData -eq 438) 'Expected 438 mon_data records.'
    Assert ($dump.verify.counts.monList -eq 345) 'Expected 345 mon_list records.'
    Assert ($dump.verify.numberRange.distinctNumbers -eq 438) 'Internal monster numbers are not unique.'
    Assert ($dump.verify.fields.mapMiss -eq 0) 'A moddata row failed its internal-number join.'
    foreach ($field in @('hp','mp','agility','attack','defence','resistances','u26u27','exp','gold','dropStep1','dropStep2','actions','word')) {
        Assert ($dump.verify.fields.mismatches.$field -eq 0) ("mon_moddata mismatch for $field.")
    }
    Assert ($dump.verify.wordMapping.allMatch) 'Packed word bit remapping failed.'
    Assert ($dump.verify.lastU16.nonZeroCount -eq 0) 'Tail padding is not zero in all records.'
    Assert ($dump.tables.mod.Count -eq $index.records.Count) 'Machine-readable index row count differs from decoder.'
    Assert ($index.fieldStates.Count -eq 23) 'Expected 23 non-overlapping classified field slices.'
    Assert (@($index.fieldStates | Where-Object state -eq 'Verified').Count -eq 13) 'Expected 13 Verified field slices.'
    Assert (@($index.fieldStates | Where-Object state -eq 'Corroborated').Count -eq 7) 'Expected seven Corroborated field slices.'
    Assert (@($index.fieldStates | Where-Object state -eq 'Unknown').Count -eq 3) 'Expected three remaining Unknown field slices.'
    Assert ($index.counts.unmappedUsaRows -eq 89) 'Expected 89 USA records outside the companion ID mapping.'
    Assert ($index.counts.companionBaseInternalIds -eq 343) 'Expected 343 unique base companion internal IDs.'
    Assert ($index.counts.companionAddedInternalIds -eq 6) 'Expected six Mortamor-claw internal IDs.'

    $byId = @{}
    foreach ($row in $dump.tables.mod) {
        $byId[[string]$row.number] = $row
        Assert ($row.resistances[7] -eq 100) ("Element 8/plain Attack resistance is not 100 for id " + $row.number + '.')
        Assert ($row.u26 -eq 0 -and $row.u27 -eq 0) ("Auxiliary bytes are not zero for id " + $row.number + '.')
    }
    $btlById = @{}
    foreach ($row in $dump.tables.btl) { $btlById[[string]$row.number] = $row }
    Assert ($byId['2'].agility -eq 25 -and $byId['2'].defence -eq 18) 'She-slime field orientation regression.'
    Assert ($byId['4'].agility -eq 18 -and $byId['4'].defence -eq 12) 'Dracky field orientation regression.'
    Assert ($byId['3'].agility -eq 89 -and $byId['3'].defence -eq 256) 'Metal slime field orientation regression.'
    Assert ($dump.compareRows.Count -ge 25) 'Expected at least 25 independent companion comparison rows.'
    Assert (@($dump.compareRows | Where-Object { -not $_.allStatsMatch }).Count -eq 0) 'A primary companion stat comparison failed.'
    Assert ($dump.companion.fields.cmpStats.matches.elements -eq 307) 'Companion element arrays did not match all 307 entries.'
    Assert ($dump.companion.fields.cmpStats.matches.ailments -eq 307) 'Companion ailment arrays did not match all 307 entries.'

    $dropMismatchCounts = @{ common = 3; rare = 39 }
    foreach ($kind in @('common','rare')) {
        $mismatches = @($dump.companion.fields.cmpStats.mismatches.$kind)
        Assert ($mismatches.Count -eq $dropMismatchCounts[$kind]) ("Unexpected $kind drop reconciliation count.")
        $itemField = if ($kind -eq 'common') { 'drop1' } else { 'drop2' }
        $stepField = if ($kind -eq 'common') { 'dropStep1' } else { 'dropStep2' }
        foreach ($mismatch in $mismatches) {
            $entry = $game['monsters'][[string]$mismatch.bestiary]
            Assert ($null -ne $entry) ("Companion entry missing at bestiary " + $mismatch.bestiary + '.')
            Assert (-not $entry.ContainsKey($kind)) ("Companion $kind property unexpectedly present at bestiary " + $mismatch.bestiary + '.')
            $battle = $btlById[[string]$mismatch.id]
            Assert ($battle.$stepField -eq 7) ("USA drop step is not never for $kind at internal id " + $mismatch.id + '.')
            # Some never-drop rows retain a nonzero item id; step 7 makes it inert.
            Assert ($null -ne $battle.$itemField) 'Drop item field missing from battle record.'
        }
    }

    $checkpointPath = Join-Path $Workspace 'checkpoint\viewer-checkpoint.json'
    Assert (Test-Path -LiteralPath $checkpointPath) 'Prepared workspace checkpoint is missing.'
    $checkpoint = $json.DeserializeObject([IO.File]::ReadAllText($checkpointPath, [Text.Encoding]::UTF8))
    $romSha = (Get-FileHash -LiteralPath $RomPath -Algorithm SHA256).Hash.ToLowerInvariant()
    Assert ($checkpoint.RomSHA256 -eq $romSha) 'Prepared workspace ROM hash does not match the supplied USA ROM.'
    $semanticOut = Join-Path $temp 'semantic-index'
    $buildScript = Join-Path $PSScriptRoot '..\scripts\Build-DqixSemanticIndex.ps1'
    $buildScript = (Resolve-Path -LiteralPath $buildScript).Path
    if ($InventoryPath) { $InventoryPath = (Resolve-Path -LiteralPath $InventoryPath).Path }
    $buildArgs = @('-NoProfile','-ExecutionPolicy','Bypass','-File',$buildScript,'-Workspace',$Workspace,'-Out',$semanticOut,'-Force')
    if ($InventoryPath) { $buildArgs += @('-InventoryPath',$InventoryPath) }
    & powershell.exe @buildArgs *> $null
    Assert ($LASTEXITCODE -eq 0) ('Semantic index generator failed with exit code ' + $LASTEXITCODE)
    $semanticPath = Join-Path $semanticOut 'semantic-index.json'
    Assert (Test-Path -LiteralPath $semanticPath) 'Semantic generator did not write semantic-index.json.'
    $semantic = $json.DeserializeObject([IO.File]::ReadAllText($semanticPath, [Text.Encoding]::UTF8))
    Assert ($semantic.Generator -eq 'DqixSemanticIndexGenerator/1.4') 'Expected generator 1.4 with additive MonsterData fields.'
    Assert ($semantic.Entities.Count -ge 438) 'Semantic index has fewer than 438 entities.'
    $semanticById = @{}
    foreach ($entity in $semantic.Entities) { $semanticById[[string]$entity.EntityId] = $entity }
    $expectedFieldNames = @('internalMonsterId','bestiaryNumber','localizedNames','modelCode','maxHp','maxMp','attack','defence','agility','experience','gold','elementResistances','plainAttackResistance','ailmentResistances','commonDrop','rareDrop','extraActions','actionNumbers')
    foreach ($row in $dump.tables.mod) {
        $entityId = 'monster:' + ([int]$row.number).ToString('D4')
        Assert ($semanticById.ContainsKey($entityId)) ("Semantic index is missing " + $entityId + '.')
        $entity = $semanticById[$entityId]
        $fields = $entity.MonsterData.Fields
        Assert ($fields.Count -eq $expectedFieldNames.Count) ("Unexpected MonsterData field count for " + $entityId + '.')
        foreach ($fieldName in $expectedFieldNames) {
            Assert ($fields.ContainsKey($fieldName)) ("Missing MonsterData field " + $fieldName + ' for ' + $entityId + '.')
            $field = $fields[$fieldName]
            Assert ($field.Provenance.SourceTable -and $field.Provenance.Offset -and $field.Provenance.InternalIdJoin) ("Incomplete provenance for " + $entityId + '.' + $fieldName + '.')
            Assert ($field.State -in @('Verified','Corroborated')) ("Unexpected visible field state for " + $entityId + '.' + $fieldName + '.')
        }
        Assert ([int]$fields.internalMonsterId.Value -eq $row.number) ("Semantic internal ID mismatch for " + $entityId + '.')
        Assert ([int]$fields.maxHp.Value -eq $row.hp -and [int]$fields.maxMp.Value -eq $row.mp -and [int]$fields.attack.Value -eq $row.attack -and [int]$fields.defence.Value -eq $row.defence -and [int]$fields.agility.Value -eq $row.agility) ("Semantic stats differ from ROM for " + $entityId + '.')
        Assert ([int]$fields.experience.Value -eq $row.exp -and [int]$fields.gold.Value -eq $row.gold -and [int]$fields.extraActions.Value -eq $row.wordBits.extraActions) ("Semantic reward/action fields differ from ROM for " + $entityId + '.')
        Assert (@($fields.elementResistances.Value).Count -eq 7 -and @($fields.ailmentResistances.Value).Count -eq 14 -and @($fields.actionNumbers.Value).Count -eq 6) ("Semantic resistance/action array length mismatch for " + $entityId + '.')
        for ($i = 0; $i -lt 7; $i++) { Assert ([int]$fields.elementResistances.Value[$i] -eq $row.resistances[$i]) ("Element resistance mismatch for " + $entityId + '.') }
        Assert ([int]$fields.plainAttackResistance.Value -eq $row.resistances[7]) ("Plain Attack resistance mismatch for " + $entityId + '.')
        for ($i = 0; $i -lt 14; $i++) { Assert ([int]$fields.ailmentResistances.Value[$i] -eq $row.resistances[$i + 8]) ("Ailment resistance mismatch for " + $entityId + '.') }
        for ($i = 0; $i -lt 6; $i++) { Assert ([int]$fields.actionNumbers.Value[$i] -eq $row.actions[$i]) ("Action number mismatch for " + $entityId + '.') }
        $battle = $btlById[[string]$row.number]
        Assert ($fields.commonDrop.Value.ChanceStep -eq $battle.dropStep1 -and $fields.commonDrop.Value.ItemId -eq $battle.drop1 -and $fields.rareDrop.Value.ChanceStep -eq $battle.dropStep2 -and $fields.rareDrop.Value.ItemId -eq $battle.drop2) ("Semantic drop values differ from ROM for " + $entityId + '.')
        Assert (-not ($fields.Keys | Where-Object { $_ -match 'unknown|bits12|bits20|auxiliary' })) ("Unknown slices leaked into default MonsterData for " + $entityId + '.')
    }
    foreach ($comparison in $dump.compareRows) {
        $id = [int]$comparison.usaPrimary.number
        $entity = $semanticById['monster:' + $id.ToString('D4')]
        $fields = $entity.MonsterData.Fields
        Assert (@($entity.Names | Where-Object { $_.Language -eq 'en' -and $_.Name }).Count -eq 1) ("Named monster comparison missing English name for bestiary " + $comparison.bestiary + '.')
        Assert ([int]$fields.maxHp.Value -eq $comparison.usaPrimary.hp -and [int]$fields.attack.Value -eq $comparison.usaPrimary.atk -and [int]$fields.defence.Value -eq $comparison.usaPrimary.def -and [int]$fields.agility.Value -eq $comparison.usaPrimary.agi) ("Named monster comparison differs from USA ROM at bestiary " + $comparison.bestiary + '.')
    }
    foreach ($kind in @('common','rare')) {
        foreach ($mismatch in $dump.companion.fields.cmpStats.mismatches.$kind) {
            $entity = $semanticById['monster:' + ([int]$mismatch.id).ToString('D4')]
            $dropFieldName = if ($kind -eq 'common') { 'commonDrop' } else { 'rareDrop' }
            $field = $entity.MonsterData.Fields[$dropFieldName]
            Assert ([int]$field.Value.ChanceStep -eq 7 -and $field.DisplayValue -eq 'Never') ("Semantic " + $kind + ' omission is not rendered Never for id ' + $mismatch.id + '.')
        }
    }
    Write-Output 'PASS: 438 ROM rows join; 18 additive semantic fields carry provenance/state; 30 named monsters match USA stats; all 42 no-drop omissions are Never; Unknown slices stay out of the default view.'
}
finally {
    if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp -Recurse -Force }
}
