[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$RomPath,
    [Parameter(Mandatory = $true)][string]$CompanionPackPath,
    [string]$IndexPath = ''
)
$ErrorActionPreference = 'Stop'
function Assert([bool]$Condition, [string]$Message) { if (-not $Condition) { throw $Message } }
$RomPath = (Resolve-Path -LiteralPath $RomPath).Path
$CompanionPackPath = (Resolve-Path -LiteralPath $CompanionPackPath).Path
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
    $dump = Get-Content -LiteralPath $dumpPath -Raw | ConvertFrom-Json
    $index = Get-Content -LiteralPath $IndexPath -Raw | ConvertFrom-Json
    $game = Get-Content -LiteralPath (Join-Path $CompanionPackPath 'data\game.json') -Raw | ConvertFrom-Json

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
            $entry = $game.monsters.PSObject.Properties[[string]$mismatch.bestiary].Value
            Assert ($entry.PSObject.Properties.Match($kind).Count -eq 0) ("Companion $kind property unexpectedly present at bestiary " + $mismatch.bestiary + '.')
            $battle = $btlById[[string]$mismatch.id]
            Assert ($battle.$stepField -eq 7) ("USA drop step is not never for $kind at internal id " + $mismatch.id + '.')
            # Some never-drop rows retain a nonzero item id; step 7 makes it inert.
            Assert ($null -ne $battle.$itemField) 'Drop item field missing from battle record.'
        }
    }
    Write-Output 'PASS: 438 records join; 13 copied fields and packed bits agree; 23 field slices classify; all 42 companion drop omissions map to USA step 7 (never); orientation and 30 companion reference rows pass.'
}
finally {
    if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp -Recurse -Force }
}
