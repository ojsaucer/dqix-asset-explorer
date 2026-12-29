[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$RomPath,
    [Parameter(Mandatory = $true)][string]$Workspace,
    [string]$InventoryPath = ''
)
$ErrorActionPreference = 'Stop'
function Assert([bool]$Condition, [string]$Message) { if (-not $Condition) { throw $Message } }
function Read-TaggedScript([string]$Path) {
    $bytes = [IO.File]::ReadAllBytes($Path)
    $count = [BitConverter]::ToInt32($bytes, 0)
    $stringStart = [BitConverter]::ToInt32($bytes, 4)
    $stringLength = [BitConverter]::ToInt32($bytes, 8)
    Assert ($count -ge 0 -and $count -le (($bytes.Length - 16) / 4)) ("Invalid script instruction count in " + $Path)
    Assert ($stringStart -ge 16 -and $stringStart + $stringLength -le $bytes.Length) ("Invalid string pool in " + $Path)
    $instructions = New-Object 'System.Collections.Generic.List[object]'
    $position = 16
    for ($index = 0; $index -lt $count; $index++) {
        Assert ($position + 4 -le $stringStart) ("Instruction header outside script in " + $Path)
        $opcode = [BitConverter]::ToUInt16($bytes, $position)
        $argc = [int]$bytes[$position + 2]
        $tagBytes = [int][Math]::Ceiling($argc / 4.0)
        $argsAt = $position + [int][Math]::Ceiling((3 + $tagBytes) / 4.0) * 4
        Assert ($argsAt + $argc * 4 -le $stringStart) ("Instruction arguments outside script in " + $Path)
        $args = New-Object 'System.Collections.Generic.List[object]'
        for ($arg = 0; $arg -lt $argc; $arg++) {
            $tag = ($bytes[$position + 3 + [int][Math]::Floor($arg / 4)] -shr (2 * ($arg % 4))) -band 3
            $raw = [BitConverter]::ToInt32($bytes, $argsAt + $arg * 4)
            if ($tag -eq 1) { $args.Add($raw) }
            elseif ($tag -eq 0 -and $raw -ge 0) {
                Assert ($raw -lt $stringLength) ("String offset outside script in " + $Path)
                $start = $stringStart + $raw; $end = $start
                while ($end -lt $stringStart + $stringLength -and $bytes[$end] -ne 0) { $end++ }
                Assert ($end -lt $stringStart + $stringLength) ("Unterminated script string in " + $Path)
                $args.Add([Text.Encoding]::GetEncoding(932).GetString($bytes, $start, $end - $start))
            }
            else { $args.Add($null) }
        }
        $instructions.Add([pscustomobject]@{ Index = $index; Offset = $position; Opcode = $opcode; Args = $args.ToArray() })
        $position = $argsAt + $argc * 4
    }
    return ,$instructions.ToArray()
}

$RomPath = (Resolve-Path -LiteralPath $RomPath).Path
$Workspace = (Resolve-Path -LiteralPath $Workspace).Path
$profilePath = Join-Path $PSScriptRoot '..\data\slime-profile-2026-12-29.json'
$profilePath = (Resolve-Path -LiteralPath $profilePath).Path
Add-Type -AssemblyName System.Web.Extensions
$json = New-Object System.Web.Script.Serialization.JavaScriptSerializer
$json.MaxJsonLength = [int]::MaxValue
$profile = $json.DeserializeObject([IO.File]::ReadAllText($profilePath, [Text.Encoding]::UTF8))
Assert ($profile['profileId'] -eq 'monster:0001' -and $profile['claims']['identity'][0]['value'] -eq 1) 'Machine-readable Slime identity claim is missing.'
Assert ($profile['claims']['identity'][3]['value'] -eq 'z000a') 'Machine-readable Slime model code differs.'
$checkpointPath = Join-Path $Workspace 'checkpoint\viewer-checkpoint.json'
Assert (Test-Path -LiteralPath $checkpointPath) 'Prepared workspace checkpoint is missing.'
$checkpoint = $json.DeserializeObject([IO.File]::ReadAllText($checkpointPath, [Text.Encoding]::UTF8))
$romSha = (Get-FileHash -LiteralPath $RomPath -Algorithm SHA256).Hash.ToLowerInvariant()
Assert ($checkpoint.RomSHA256 -eq $romSha) 'Prepared workspace ROM hash does not match the supplied USA ROM.'

$prm = Join-Path $Workspace 'UNPACKED\data\data\prm'
$modPath = Join-Path $prm 'mon_moddata.nat'
$btlPath = Join-Path $prm 'mon_btldata.nat'
Assert ((Test-Path -LiteralPath $modPath) -and (Test-Path -LiteralPath $btlPath)) 'Monster tables are missing from the prepared workspace.'
$mod = [IO.File]::ReadAllBytes($modPath); $btl = [IO.File]::ReadAllBytes($btlPath)
Assert ([BitConverter]::ToUInt32($mod, 0) -eq 438) 'Expected 438 mon_moddata records.'
Assert ($mod.Length -eq 4 + 438 * 64) 'mon_moddata length does not match 438 x 64-byte records.'
Assert ($btl.Length -eq 4 + 438 * 132) 'mon_btldata length does not match 438 x 132-byte records.'
$modRow = 4; $btlRow = 4
Assert ([BitConverter]::ToUInt16($mod, $modRow) -eq 1) 'Slime moddata internal ID mismatch.'
Assert (([BitConverter]::ToUInt16($btl, $btlRow) -band 0x7fff) -eq 1) 'Slime battle row internal ID mismatch.'
$direct = @{
    maxHp = [BitConverter]::ToUInt16($mod, $modRow + 2); maxMp = [BitConverter]::ToUInt16($mod, $modRow + 4)
    agility = [BitConverter]::ToUInt16($mod, $modRow + 6); attack = [BitConverter]::ToUInt16($mod, $modRow + 8)
    defence = [BitConverter]::ToUInt16($mod, $modRow + 10); experience = [BitConverter]::ToUInt32($mod, $modRow + 40)
    gold = [BitConverter]::ToUInt32($mod, $modRow + 44)
}
foreach ($pair in @(@('maxHp',8),@('maxMp',2),@('attack',10),@('defence',7),@('agility',7),@('experience',2),@('gold',4))) {
    Assert ([int]$direct[$pair[0]] -eq [int]$pair[1]) ("USA Slime " + $pair[0] + ' value mismatch.')
}
Assert ([BitConverter]::ToUInt16($btl, $btlRow + 4) -eq 22000 -and [int]$btl[$btlRow + 2] -eq 1) 'Common drop item/step mismatch.'
Assert ([BitConverter]::ToUInt16($btl, $btlRow + 6) -eq 22087 -and [int]$btl[$btlRow + 3] -eq 2) 'Rare drop item/step mismatch.'
Assert ([BitConverter]::ToUInt32($btl, $btlRow + 8) -eq 2 -and [BitConverter]::ToUInt16($btl, $btlRow + 12) -eq 4) 'Battle reward values mismatch.'
Assert ([BitConverter]::ToUInt16($btl, $btlRow + 0x5c) -eq 8 -and [BitConverter]::ToUInt16($btl, $btlRow + 0x5e) -eq 2 -and [BitConverter]::ToUInt16($btl, $btlRow + 0x60) -eq 10 -and [BitConverter]::ToUInt16($btl, $btlRow + 0x62) -eq 7 -and [BitConverter]::ToUInt16($btl, $btlRow + 0x64) -eq 7) 'Battle stats disagree with Slime profile.'
Assert ($profile['claims']['gameplay'][0]['value'] -eq 8 -and $profile['claims']['gameplay'][1]['value'] -eq 2 -and $profile['claims']['gameplay'][2]['value'] -eq 10 -and $profile['claims']['gameplay'][3]['value'] -eq 7 -and $profile['claims']['gameplay'][4]['value'] -eq 7) 'Machine-readable verified stat values differ.'
Assert ($profile['claims']['gameplay'][10]['value']['chanceText'] -eq '1/8' -and $profile['claims']['gameplay'][11]['value']['chanceText'] -eq '1/16') 'Machine-readable drop chance text differs.'
for ($i = 0; $i -lt 22; $i++) { Assert ([int]$mod[$modRow + 0x10 + $i] -eq [int]$btl[$btlRow + 0x6c + $i]) ("Slime resistance copy mismatch at index " + $i) }

$semanticOut = Join-Path $env:TEMP ('dqix-slime-semantic-' + [guid]::NewGuid().ToString('N'))
try {
    $buildScript = (Resolve-Path (Join-Path $PSScriptRoot '..\scripts\Build-DqixSemanticIndex.ps1')).Path
    $buildArgs = @('-NoProfile','-ExecutionPolicy','Bypass','-File',$buildScript,'-Workspace',$Workspace,'-Out',$semanticOut,'-Force')
    if ($InventoryPath) { $buildArgs += @('-InventoryPath',(Resolve-Path -LiteralPath $InventoryPath).Path) }
    & powershell.exe @buildArgs *> $null
    Assert ($LASTEXITCODE -eq 0) ('Semantic generator failed with exit code ' + $LASTEXITCODE)
    $semanticPath = Join-Path $semanticOut 'semantic-index.json'
    Assert (Test-Path -LiteralPath $semanticPath) 'Semantic index output is missing.'
    $semantic = $json.DeserializeObject([IO.File]::ReadAllText($semanticPath, [Text.Encoding]::UTF8))
    $entity = @($semantic.Entities | Where-Object { $_.EntityId -eq 'monster:0001' })[0]
    Assert ($null -ne $entity) 'Semantic entity monster:0001 is missing.'
    $fields = $entity.MonsterData.Fields
    Assert ($fields.modelCode.Value -eq 'z000a' -and $fields.bestiaryNumber.Value -eq 1) 'Semantic Slime identity mismatch.'
    Assert ($fields.internalMonsterId.Value -eq 1) 'Semantic internal ID mismatch.'
    foreach ($name in @('maxHp','maxMp','attack','defence','agility','experience','gold','elementResistances','plainAttackResistance','ailmentResistances','commonDrop','rareDrop','extraActions','actionNumbers')) {
        Assert ($fields.ContainsKey($name)) ("Missing semantic Slime field " + $name)
        Assert ($fields[$name].State -in @('Verified','Corroborated')) ("Bad field state for " + $name)
    }
    Assert ($fields.commonDrop.Value.ItemId -eq 22000 -and $fields.commonDrop.Value.ChanceStep -eq 1) 'Semantic common drop mismatch.'
    Assert ($fields.rareDrop.Value.ItemId -eq 22087 -and $fields.rareDrop.Value.ChanceStep -eq 2) 'Semantic rare drop mismatch.'
    Assert (@($entity.Names | Where-Object { $_.Confidence -eq 'verified' }).Count -eq 5) 'Expected five verified Slime language names.'
    $modelRel = @($entity.Relationships | Where-Object { $_.Type -eq 'model' -and $_.Confidence -eq 'verified' })
    Assert ($modelRel.Count -eq 1 -and $modelRel[0].TargetResourceId -eq 'fat:6451!165!1!5') 'Verified Slime model relationship missing.'
    $animationRel = @($entity.Relationships | Where-Object Type -eq 'animation')
    Assert ($animationRel.Count -eq 12) 'Expected 12 package animation/config relationships.'
    Assert (@($animationRel | Where-Object Confidence -ne 'inferred').Count -eq 0) 'An animation assignment is incorrectly labelled established.'
    Assert (@($profile['claims']['modelAndAnimations']['animations']).Count -eq 12) 'Machine-readable Slime animation membership list is incomplete.'
    Assert (@($profile['claims']['modelAndAnimations']['animations'] | Where-Object { $_['modelLinkState'] -ne 'Inferred' -or $_['membershipState'] -ne 'Verified' }).Count -eq 0) 'Machine-readable animation confidence labels are incorrect.'
    $variantIds = @($entity.Relationships | Where-Object Type -eq 'variant' | ForEach-Object TargetEntityId | Sort-Object)
    Assert (($variantIds -join ',') -eq 'monster:0266,monster:0267,monster:0290,monster:0291') 'Slime variant semantic IDs mismatch.'

    $root = Join-Path $Workspace 'UNPACKED\data\data'
    $field = Read-TaggedScript (Join-Path $root 'prm\encfld.bin')
    $maplist = Read-TaggedScript (Join-Path $root 'map\maplist9.bin')
    $currentMap = 0; $currentZone = -1; $slimeRows = @()
    foreach ($instruction in $field) {
        if ($instruction.Opcode -eq 0x69 -and $instruction.Args.Count -gt 0) { $currentMap = [int]$instruction.Args[0]; $currentZone = -1 }
        elseif ($instruction.Opcode -eq 0x68 -and $instruction.Args.Count -gt 0) { $currentZone = [int]$instruction.Args[0] }
        elseif ($instruction.Opcode -eq 0x67 -and $instruction.Args.Count -gt 0 -and (($instruction.Args[0] -band 0xfff) -eq 1)) {
            $slimeRows += [pscustomobject]@{ Map = $currentMap; Zone = $currentZone; Index = $instruction.Index; Offset = $instruction.Offset }
        }
    }
    Assert ($slimeRows.Count -eq 3) 'USA encounter script did not produce the three documented Slime rows.'
    Assert (($slimeRows | ForEach-Object { $_.Map } | Sort-Object -Unique) -join ',' -eq '20001,20043') 'Slime encounter map IDs mismatch.'
    Assert (($slimeRows | ForEach-Object { $_.Zone } | Sort-Object) -join ',' -eq '12,14,280') 'Slime encounter zone IDs mismatch.'
    $areaByMap = @{}
    foreach ($instruction in $maplist) {
        if ($instruction.Opcode -eq 0x67 -and $instruction.Args.Count -eq 22 -and $instruction.Args[0] -is [int] -and $instruction.Args[4] -is [string]) {
            $areaByMap[[string]$instruction.Args[0]] = [string]$instruction.Args[4]
        }
    }
    Assert ($areaByMap['20001'] -eq 'F01' -and $areaByMap['20043'] -eq 'F43') 'Slime map IDs do not join to documented area codes.'
    Assert (@($areaByMap['20001'],$areaByMap['20043'] | Sort-Object -Unique).Count -eq 2) 'Expected two verified area codes.'
    Assert ($profile['claims']['maps']['areaCount'] -eq 2 -and (@($profile['claims']['maps']['areaCodes'] | Sort-Object) -join ',') -eq 'F01,F43') 'Machine-readable Slime map area claims differ.'
    Write-Output 'PASS: Slime identity chain, 7 verified stats/rewards, resistance bytes, both drop steps, 5 ROM names, verified model, 12 inferred animation links, 4 variant IDs, and 3 USA encounter rows across F01/F43.'
}
finally {
    if (Test-Path -LiteralPath $semanticOut) { Remove-Item -LiteralPath $semanticOut -Recurse -Force }
}
