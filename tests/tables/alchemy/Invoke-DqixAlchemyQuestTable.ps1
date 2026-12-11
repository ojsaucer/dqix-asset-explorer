# Read-only alchemy and quest table pass. It seeks into the retail ROM at the offsets the census
# recorded, reads only those bytes, and writes CSV and JSON to -Out. The ROM is opened read-only and
# nothing is written to it or to a prepared workspace.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Rom,
    [string]$Out = (Join-Path $env:TEMP 'a03-tables')
)
$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $PSScriptRoot 'DqixAlchemyQuestTable.cs') -ReferencedAssemblies @('System.Core') -ErrorAction Stop

# Absolute ROM offsets and sizes taken from the v3 census (tests/census). A member offset is relative
# to its GPC2 container, so the two are added here.
$files = @(
    @{ name = 'recipe_en.bin';     at = (78144512 + 11720); size = 41392;  container = 78144512 },
    @{ name = 'itemname_en.nat';   at = (227119616 + 26332); size = 56756; container = 227119616 },
    @{ name = 'questmsg_en.bin';   at = (202147328 + 54064); size = 129920; container = 202147328 },
    @{ name = 'questidtbl.bin';    at = 202144768; size = 2512;  container = -1 },
    @{ name = 'questorder3.bin';   at = 202418176; size = 10656; container = -1 },
    @{ name = 'questcancel.bin';   at = 202140160; size = 4352;  container = -1 }
)

if (-not (Test-Path -LiteralPath $Out)) { New-Item -ItemType Directory -Path $Out -Force | Out-Null }
$outPath = (Resolve-Path -LiteralPath $Out).Path
$stream = [System.IO.File]::Open((Resolve-Path -LiteralPath $Rom).Path, 'Open', 'Read', 'ReadWrite')
try
{
    $bytes = @{}
    foreach ($file in $files)
    {
        $buffer = New-Object byte[] $file.size
        $stream.Position = [long]$file.at
        $read = 0
        while ($read -lt $file.size)
        {
            $n = $stream.Read($buffer, $read, $file.size - $read)
            if ($n -le 0) { throw ($file.name + ': ROM ends before ' + $file.size + ' bytes') }
            $read += $n
        }
        if ($file.container -ge 0)
        {
            $magic = New-Object byte[] 4
            $stream.Position = [long]$file.container
            [void]$stream.Read($magic, 0, 4)
            $text = [System.Text.Encoding]::ASCII.GetString($magic)
            if ($text -ne 'GPC2' -and $text -ne 'GPC1') { throw ($file.name + ': container at ' + $file.container + ' is ' + $text + ', not GPC1/GPC2') }
            Write-Host ($file.name + ': ' + $file.size + ' B from GPC2 at ' + $file.container + '+' + ($file.at - $file.container))
        }
        else
        {
            Write-Host ($file.name + ': ' + $file.size + ' B at ' + $file.at)
        }
        $bytes[$file.name] = $buffer
    }
}
finally { $stream.Dispose() }

# GPC2 members are stored behind a 4-byte prefix; the raw files are not.
foreach ($member in @('recipe_en.bin', 'itemname_en.nat', 'questmsg_en.bin'))
{
    $method = ''
    $bytes[$member] = [DqixAlchemyQuestTable]::Unpack($bytes[$member], [ref]$method)
    Write-Host ($member + ': unpacked ' + $method + ' to ' + $bytes[$member].Length + ' B')
}

# Item names: the join that turns ids into names the game itself shows.
$names = [DqixAlchemyQuestTable]::ReadItemNames($bytes['itemname_en.nat'])
Write-Host ('item names: ' + $names.Count + ' records, string pool at ' + $names.PoolAt)

$recordCount = 0; $tag66 = 0
$recipes = [DqixAlchemyQuestTable]::ReadRecipes($bytes['recipe_en.bin'], $names, [ref]$recordCount, [ref]$tag66)
Write-Host ('recipe records: ' + $recordCount + ', count record tag 0x66: ' + $tag66 + ', recipes: ' + $recipes.Count)
$numbers = @{}
$nullName = 0; $withNames = 0
foreach ($row in $recipes)
{
    $numbers[$row.Number] = 1
    if ($row.ResultName.Length -eq 0) { $nullName++ } else { $withNames++ }
}
$missing = @()
for ($i = 1; $i -le 471; $i++) { if (-not $numbers.ContainsKey($i)) { $missing += $i } }
Write-Host ('recipe numbers: distinct ' + $numbers.Count + ', missing ' + ($missing -join ',') + ', result names joined ' + $withNames + ', unjoined ' + $nullName)

$stringOffset = 0; $stringCount = 0
$quests = [DqixAlchemyQuestTable]::ReadQuestMessages($bytes['questmsg_en.bin'], [ref]$stringOffset, [ref]$stringCount)
Write-Host ('quest records: ' + $quests.Count + ', string table at ' + $stringOffset + ' with ' + $stringCount + ' strings')
$named = 0
$min = 9999; $max = -1
foreach ($row in $quests) { if ($row.Texts[0].Length -gt 0) { $named++ }; if ($row.Number -lt $min) { $min = $row.Number }; if ($row.Number -gt $max) { $max = $row.Number } }
Write-Host ('quest numbers: ' + $min + '..' + $max + ', rows with a name: ' + $named + ' of ' + $quests.Count)

$alchemyCsv = Join-Path $outPath 'alchemy.csv'
$alchemyJson = Join-Path $outPath 'alchemy.json'
$questCsv = Join-Path $outPath 'quests.csv'
$questJson = Join-Path $outPath 'quests.json'
[DqixAlchemyQuestTable]::WriteAlchemy($recipes, $alchemyCsv, $alchemyJson)
[DqixAlchemyQuestTable]::WriteQuests($quests, $questCsv, $questJson, $null)

Write-Host ('wrote ' + $alchemyCsv + ' (' + (Get-Item $alchemyCsv).Length + ' B)')
Write-Host ('wrote ' + $alchemyJson + ' (' + (Get-Item $alchemyJson).Length + ' B)')
Write-Host ('wrote ' + $questCsv + ' (' + (Get-Item $questCsv).Length + ' B)')
Write-Host ('wrote ' + $questJson + ' (' + (Get-Item $questJson).Length + ' B)')

Write-Host '--- first five recipes'
for ($i = 0; $i -lt [Math]::Min(5, $recipes.Count); $i++)
{
    $r = $recipes[$i]
    Write-Host ('  #' + $r.Number + ' ' + $r.ResultName + ' (id ' + $r.ResultId + ') = ' + $r.N1 + 'x ' + $r.Ing1Name + ', ' + $r.N2 + 'x ' + $r.Ing2Name + ', ' + $r.N3 + 'x ' + $r.Ing3Name + '; ' + $r.Success + '%')
}
Write-Host '--- first five quests'
for ($i = 0; $i -lt [Math]::Min(5, $quests.Count); $i++)
{
    $q = $quests[$i]
    Write-Host ('  #' + $q.Number + ' ' + $q.Texts[0])
}
