[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$RomPath,
    [Parameter(Mandatory = $true)][string]$Workspace,
    [string]$InventoryPath = ''
)
$ErrorActionPreference = 'Stop'
function Assert([bool]$Condition, [string]$Message) { if (-not $Condition) { throw $Message } }
$RomPath = (Resolve-Path -LiteralPath $RomPath).Path
$Workspace = (Resolve-Path -LiteralPath $Workspace).Path
$checkpointPath = Join-Path $Workspace 'checkpoint\viewer-checkpoint.json'
Assert (Test-Path -LiteralPath $checkpointPath) 'Prepared workspace checkpoint is missing.'
$checkpoint = Get-Content -LiteralPath $checkpointPath -Raw -Encoding UTF8 | ConvertFrom-Json
$romSha = (Get-FileHash -LiteralPath $RomPath -Algorithm SHA256).Hash.ToLowerInvariant()
Assert ($checkpoint.RomSHA256 -eq $romSha) 'Prepared workspace ROM hash does not match the supplied ROM.'
$bun = (Get-Command bun.exe -ErrorAction SilentlyContinue).Source
if (-not $bun) { $bun = (Get-Command bun -ErrorAction SilentlyContinue).Source }
if (-not $bun) {
    $candidate = Join-Path $env:LOCALAPPDATA 'Programs\@codebufffreebuff-desktop\resources\bun\bun.exe'
    if (Test-Path -LiteralPath $candidate) { $bun = $candidate }
}
Assert ([bool]$bun) 'Bun is required to build the connected monster profile index.'
$temp = Join-Path $env:TEMP ('dqix-monster-profiles-' + [guid]::NewGuid().ToString('N'))
try {
    $null = New-Item -ItemType Directory -Path $temp
    $semanticOut = Join-Path $temp 'semantic'
    $buildScript = (Resolve-Path (Join-Path $PSScriptRoot '..\scripts\Build-DqixSemanticIndex.ps1')).Path
    $buildArgs = @('-NoProfile','-ExecutionPolicy','Bypass','-File',$buildScript,'-Workspace',$Workspace,'-Out',$semanticOut,'-Force')
    if ($InventoryPath) { $buildArgs += @('-InventoryPath',(Resolve-Path -LiteralPath $InventoryPath).Path) }
    & powershell.exe @buildArgs *> $null
    Assert ($LASTEXITCODE -eq 0) ('Semantic index generator failed with exit code ' + $LASTEXITCODE)
    $semanticPath = Join-Path $semanticOut 'semantic-index.json'
    Assert (Test-Path -LiteralPath $semanticPath) 'Semantic index generator did not write its JSON output.'
    $generatedPath = Join-Path $temp 'monster-profiles.json'
    $profileBuilder = (Resolve-Path (Join-Path $PSScriptRoot '..\research\monster-records-2026-12-29\build-monster-profiles.mjs')).Path
    & $bun $profileBuilder $semanticPath $Workspace $generatedPath *> $null
    Assert ($LASTEXITCODE -eq 0) ('Monster profile generator failed with exit code ' + $LASTEXITCODE)
    Assert (Test-Path -LiteralPath $generatedPath) 'Monster profile generator did not write its output.'
    Add-Type -AssemblyName System.Web.Extensions
    $json = New-Object System.Web.Script.Serialization.JavaScriptSerializer
    $json.MaxJsonLength = [int]::MaxValue
    $json.RecursionLimit = 512
    $generated = $json.DeserializeObject([IO.File]::ReadAllText($generatedPath, [Text.Encoding]::UTF8))
    $checkedPath = (Resolve-Path (Join-Path $PSScriptRoot '..\data\monster-profiles-2026-12-29.json')).Path
    $checked = $json.DeserializeObject([IO.File]::ReadAllText($checkedPath, [Text.Encoding]::UTF8))
    $generatedHash = (Get-FileHash -LiteralPath $generatedPath -Algorithm SHA256).Hash
    $checkedHash = (Get-FileHash -LiteralPath $checkedPath -Algorithm SHA256).Hash
    Assert ($generatedHash -eq $checkedHash) 'Checked-in full profile data does not match its ROM/semantic-index regeneration.'
    Assert ($generated.summary.profiles -eq 438 -and $checked.summary.profiles -eq 438) 'Expected exactly 438 profiles.'
    Assert ($generated.profiles.Count -eq 438 -and $checked.profiles.Count -eq 438) 'Profile rows do not close at 438.'
    foreach ($key in @('uniqueInternalIds','battleRecordJoins','gameplayFieldSets','modelCodeFields','verifiedModelLinks','monsterInfoRows','profilesWithEncounterRows','encounterRows','mappedEncounterRows','unmappedEncounterRows','mapAreas','mapAreasWithEncounterRows','animationLinks','verifiedAnimationLinks','inferredAnimationLinks')) {
        Assert ($generated.summary[$key] -eq $checked.summary[$key]) ("Checked-in summary mismatch for " + $key)
    }
    Assert ($checked.summary.uniqueInternalIds -eq 438 -and $checked.summary.battleRecordJoins -eq 438 -and $checked.summary.gameplayFieldSets -eq 438 -and $checked.summary.modelCodeFields -eq 438 -and $checked.summary.verifiedModelLinks -eq 438 -and $checked.summary.monsterInfoRows -eq 438) 'A complete identity/model/gameplay join count is not 438.'
    Assert ($checked.summary.bestiaryPopulated -eq 429 -and $checked.summary.englishNamed -eq 437) 'Bestiary/name join counts changed.'
    foreach ($language in @('de','en','es','fr','it')) { Assert ($checked.summary.localizedNamesByLanguage[$language] -eq 437) ("Localized name count changed for " + $language) }
    Assert ($checked.summary.profilesWithEncounterRows -eq 260 -and $checked.summary.encounterRows -eq 1044 -and $checked.summary.mappedEncounterRows -eq 1044 -and $checked.summary.unmappedEncounterRows -eq 0 -and $checked.summary.mapAreas -eq 872 -and $checked.summary.mapAreasWithEncounterRows -eq 210) 'Encounter count or map-area join mismatch.'
    Assert ($checked.summary.animationLinks -eq 5419 -and $checked.summary.verifiedAnimationLinks -eq 2826 -and $checked.summary.inferredAnimationLinks -eq 2593) 'Animation confidence counts mismatch.'
    Assert (($checked.summary.joinExceptions.bestiaryNumberZero.Count -eq 9) -and ($checked.summary.joinExceptions.englishNameMissing.Count -eq 1) -and ($checked.summary.joinExceptions.englishNameMissing[0] -eq 900) -and ($checked.summary.joinExceptions.monsterInfoRowsMissing.Count -eq 0)) 'Join exception list is incomplete or unexpected.'
    Assert ((@($checked.summary.joinExceptions.bestiaryNumberZero | Sort-Object) -join ',') -eq '509,510,776,777,778,779,800,801,900') 'Bestiary-zero ID list differs.'
    Assert ($checked.summary.joinExceptions.encounterRowsMissing.Count -eq (438 - 260)) 'Encounter no-row list does not cover every profile without an encounter row.'

    $byId = @{}
    foreach ($profile in $checked.profiles) {
        $id = [int]$profile.fields.internalMonsterId.Value
        Assert (-not $byId.ContainsKey([string]$id)) ("Duplicate profile id " + $id)
        $byId[[string]$id] = $profile
        Assert ($profile.entityId -eq ('monster:' + $id.ToString('D4'))) ("Entity id mismatch for " + $id)
        Assert ($profile.battleRecord.state -eq 'Verified') ("Battle row is not Verified for " + $id)
        Assert ($profile.model.state -eq 'Verified') ("Model join is not Verified for " + $id)
        Assert ($profile.monsterInfo.state -eq 'Verified') ("mons_info2 row is not Verified for " + $id)
        Assert ($profile.fields.Count -eq 18) ("Expected 18 gameplay fields for " + $id)
        foreach ($fieldName in $profile.fields.Keys) {
            $field = $profile.fields[$fieldName]
            Assert ($field.State -in @('Verified','Corroborated','Candidate','Conflicting','Unknown')) ("Invalid state for " + $id + '.' + $fieldName)
            Assert ($field.Provenance.SourceTable -and $field.Provenance.Offset -and $field.Provenance.InternalIdJoin) ("Missing provenance for " + $id + '.' + $fieldName)
        }
        Assert ($profile.encounters.state -in @('Corroborated','Unknown') -and $profile.encounters.source) ("Encounter evidence is not classified for " + $id)
        foreach ($row in $profile.encounters.value) {
            Assert ($row.byteState -eq 'Verified' -and $row.interpretationState -eq 'Corroborated') ("Encounter evidence state mismatch for " + $id)
            Assert ([int]$row.internalMonsterId -eq $id) ("Encounter record joined to wrong profile for " + $id)
            Assert (-not [string]::IsNullOrEmpty([string]$row.areaCode)) ("Encounter row has no unique map area for " + $id)
        }
        foreach ($link in $profile.animations.value) {
            Assert ($link.membershipState -eq 'Verified') ("Animation package membership is not verified for " + $id)
            Assert ($link.assignmentState -in @('Verified','Inferred')) ("Animation assignment is unclassified for " + $id)
            if ($link.assignmentState -eq 'Verified') { Assert (@($profile.monsterInfo.value | Where-Object { $_ -ceq $link.clipName }).Count -gt 0) ("Verified animation is absent from mons_info2 for " + $id) }
        }
    }
    Assert ($byId.Count -eq 438) 'Not all 438 internal ids are represented.'
    $noEncounterIds = @($checked.profiles | Where-Object { @($_.encounters.value).Count -eq 0 } | ForEach-Object { [int]$_.fields.internalMonsterId.Value } | Sort-Object)
    Assert (($noEncounterIds -join ',') -eq (@($checked.summary.joinExceptions.encounterRowsMissing | Sort-Object) -join ',')) 'Encounter exception ID list differs from profiles without rows.'
    $slime = $byId['1']
    Assert ($slime.fields.modelCode.Value -eq 'z000a' -and $slime.monsterInfo.value.Count -eq 9) 'Slime animation model record mismatch.'
    Assert (@($slime.animations.value | Where-Object assignmentState -eq 'Verified').Count -eq 9 -and @($slime.animations.value | Where-Object assignmentState -eq 'Inferred').Count -eq 3) 'Slime verified/inferred animation split mismatch.'
    Write-Output 'PASS: 438/438 profile IDs, battle rows, gameplay field sets, model joins and mons_info2 rows; 437 English names and 429 nonzero bestiary IDs; 260 encounter profiles / 1044 rows / 210 of 872 maplist areas; 2826 verified and 2593 inferred animation links; all fields have state and provenance.'
}
finally {
    if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp -Recurse -Force }
}
