# Regression check for the semantic reader's Actions0/Actions1 fields (USA ROM, read-only).
# Compiles the semantic reader with the same files as scripts/Build-DqixSemanticIndex.ps1, decodes
# itemdt_w_en.nat and itemdt_t_en.nat from the retail ROM, and calls the private table readers.
# Copper sword 20004 must report Actions0=252 and Actions1=252 (the old reader returned 0/0 from
# the wrong record offset). A weapon with a real second action (lightning conductor 20407: 252/375)
# and tools (medicinal herb 22000: 255/255) guard both fields and the unchanged tool reader.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Rom,
    [string]$Out = (Join-Path $env:TEMP 'a4-semantic-actions')
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
if (-not (Test-Path -LiteralPath $Out)) { New-Item -ItemType Directory -Path $Out -Force | Out-Null }
$outPath = (Resolve-Path -LiteralPath $Out).Path
$romPath = (Resolve-Path -LiteralPath $Rom).Path

if (-not ('DqixSemanticIndexGenerator' -as [type])) {
    $files = @(
        'src/DqixDesktop/Containers/DqixGpcVerifier.cs',
        'src/DqixDesktop/Export/DqixExportRules.cs',
        'src/DqixDesktop/Containers/DqixGp2Extractor.cs',
        'src/DqixDesktop/Containers/DqixAssetContainers.cs',
        'src/DqixDesktop/Graphics/DqixTextureEvidence.cs',
        'src/DqixDesktop/Semantic/DqixSemanticIndexGenerator.cs',
        'src/DqixDesktop/Semantic/DqixSemanticEquipmentItems.cs'
    ) | ForEach-Object { Join-Path $repo $_ }
    Add-Type -Path $files -ReferencedAssemblies @('System.Drawing', 'System.Web.Extensions')
}

function Read-RomBytes([string]$path, [long]$offset, [int]$length) {
    $stream = [System.IO.File]::OpenRead($path)
    try {
        $buffer = New-Object byte[] $length
        $stream.Position = $offset
        $read = 0
        while ($read -lt $length) {
            $got = $stream.Read($buffer, $read, $length - $read)
            if ($got -le 0) { throw ('Short read at ' + $offset) }
            $read += $got
        }
        return $buffer
    }
    finally { $stream.Dispose() }
}

function Get-Field([object]$row, [string]$name) {
    $field = $row.GetType().GetField($name, [System.Reflection.BindingFlags]'Public,NonPublic,Instance')
    if ($null -eq $field) { throw ('Missing field ' + $name) }
    return $field.GetValue($row)
}

$checks = New-Object System.Collections.Generic.List[string]
$failures = New-Object System.Collections.Generic.List[string]
function Check([bool]$condition, [string]$text) {
    if ($condition) { $checks.Add('PASS ' + $text) } else { $failures.Add('FAIL ' + $text) }
}

$type = [DqixSemanticIndexGenerator]
$flags = [System.Reflection.BindingFlags]'NonPublic,Static'

# itemdt_w.gp2 container at ROM offset 226,589,696, size 53,640 (USA inventory).
$weaponArchive = [DqixGpcVerifier]::Read((Read-RomBytes $romPath 226589696 53640))
$weaponMember = $weaponArchive.Members | Where-Object { $_.Name -eq 'itemdt_w_en.nat' }
Check ($null -ne $weaponMember) 'itemdt_w_en.nat member decoded'
$readEquip = $type.GetMethod('ReadEquipTable', $flags)
$equipArgs = [object[]]@($weaponMember.Data, 'w', 'weapon', 'itemdt_w_en.nat', 0, '')
$equipRows = $readEquip.Invoke($null, $equipArgs)
Check ([int]$equipRows.Count -eq 268) 'weapon table has 268 records'
Check ([int]$equipArgs[4] -eq 268) 'weapon names block has 268 names'

$copper = $equipRows[20004]
Check ($null -ne $copper) 'copper sword 20004 exists in weapon table'
Check ([int](Get-Field $copper 'EntryIndex') -eq 44) 'copper sword entry index 44'
Check ([int](Get-Field $copper 'RecordOffset') -eq 1424) 'copper sword reader record offset 1424'
Check ([int](Get-Field $copper 'Actions0') -eq 252) 'copper sword Actions0 = 252'
Check ([int](Get-Field $copper 'Actions1') -eq 252) 'copper sword Actions1 = 252 (was 0)'
Check ([int](Get-Field $copper 'PriceWord') -eq 15) 'copper sword sell word 15'
Check ([int](Get-Field $copper 'PriceCode') -eq 0xFFFC) 'copper sword buy code 0xFFFC'

$conductor = $equipRows[20407]
Check ($null -ne $conductor) 'lightning conductor 20407 exists in weapon table'
Check ([int](Get-Field $conductor 'Actions0') -eq 252) 'lightning conductor Actions0 = 252'
Check ([int](Get-Field $conductor 'Actions1') -eq 375) 'lightning conductor Actions1 = 375'

# itemdt_t.gp2 container at ROM offset 226,537,984, size 32,752 (USA inventory).
$toolArchive = [DqixGpcVerifier]::Read((Read-RomBytes $romPath 226537984 32752))
$toolMember = $toolArchive.Members | Where-Object { $_.Name -eq 'itemdt_t_en.nat' }
Check ($null -ne $toolMember) 'itemdt_t_en.nat member decoded'
$readTools = $type.GetMethod('ReadToolsTable', $flags)
$toolArgs = [object[]]@($toolMember.Data, 'en', 0)
$toolRows = $readTools.Invoke($null, $toolArgs)
Check ([int]$toolRows.Count -eq 234) 'tools table has 234 records'
Check ([int]$toolArgs[2] -eq 234) 'tools names block has 234 names'
$herb = $toolRows[22000]
Check ($null -ne $herb) 'medicinal herb 22000 exists in tools table'
Check ([int](Get-Field $herb 'Actions0') -eq 255) 'medicinal herb Actions0 = 255'
Check ([int](Get-Field $herb 'Actions1') -eq 255) 'medicinal herb Actions1 = 255'
$wing = $toolRows[22002]
Check ($null -ne $wing) 'chimaera wing 22002 exists in tools table'
Check ([int](Get-Field $wing 'Actions0') -eq 398) 'chimaera wing Actions0 = 398'
Check ([int](Get-Field $wing 'Actions1') -eq 398) 'chimaera wing Actions1 = 398'

$report = New-Object System.Collections.Generic.List[string]
$report.Add('semantic actions regression (USA ROM)')
$report.AddRange($checks)
$report.AddRange($failures)
$report.Add(('checks passed: ' + $checks.Count + '; failed: ' + $failures.Count))
$reportPath = Join-Path $outPath 'semantic-actions-regression.txt'
[System.IO.File]::WriteAllLines($reportPath, $report, (New-Object System.Text.UTF8Encoding($false)))
foreach ($line in $report) { Write-Host $line }
if ($failures.Count -gt 0) { throw ($failures.Count.ToString() + ' semantic action checks failed; see ' + $reportPath) }
