[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
# Phase 0 ownership check. The map is per file (dqix-file-owners.json) and this suite fails when the map
# and the tree disagree: a production file with no owner, an owner not in A1..A4, a stale map entry, two
# copies of one source with different owners, or a second copy of a component that the map does not name.
$checks = 0
$codeRoot = Split-Path -Parent $PSScriptRoot
$scriptsRoot = $PSScriptRoot
function Assert([bool]$Ok, [string]$Message) { if (!$Ok) { throw $Message }; $script:checks++ }
$mapPath = Join-Path $PSScriptRoot '..\dqix-file-owners.json'
Assert (Test-Path -LiteralPath $mapPath) 'dqix-file-owners.json is missing.'
$map = Get-Content -LiteralPath $mapPath -Raw | ConvertFrom-Json
Assert ($map.SchemaVersion -eq 1) 'Ownership map schema version is not 1.'
$owners = @{}
foreach ($property in $map.Files.PSObject.Properties) { $owners[$property.Name] = [string]$property.Value }
$allowed = @('A1','A2','A3','A4')

# The same production set the map was made from.
$set = New-Object 'System.Collections.Generic.SortedSet[string]' ([StringComparer]::Ordinal)
foreach ($name in @((Get-Content -LiteralPath (Join-Path $PSScriptRoot '..\dqix-release-files.json') -Raw | ConvertFrom-Json).Files)) { [void]$set.Add($name) }
foreach ($file in Get-ChildItem -LiteralPath $codeRoot -File -Filter '*.cs') { [void]$set.Add($file.Name) }
foreach ($file in Get-ChildItem -LiteralPath (Join-Path $codeRoot 'src\DqixDesktop') -Recurse -File -Filter '*.cs') {
    # Build output is not a production file: a publish folder holds copies of the sources it compiled,
    # and a gate that counted them would fail on any machine that has built once.
    $relative = $file.FullName.Substring($codeRoot.Length + 1)
    if ($relative -match '(^|(\\|/))(bin|obj)(\\|/)') { continue }
    $relative = $relative -replace '\\', '/'
    [void]$set.Add($relative)
}
foreach ($folder in @($codeRoot, $scriptsRoot)) {
    foreach ($file in Get-ChildItem -LiteralPath $folder -File -Filter '*.ps1') {
        if ($file.Name -like 'Test-*') { continue }
        [void]$set.Add($file.Name)
    }
}
Assert ($set.Count -gt 250) "Production set is implausibly small: $($set.Count)"

$unowned = @($set | Where-Object { !$owners.Contains($_) })
Assert ($unowned.Count -eq 0) ('Production file with no owner: ' + (($unowned | Select-Object -First 10) -join ', '))
$stale = @($owners.Keys | Where-Object { !$set.Contains($_) })
Assert ($stale.Count -eq 0) ('Ownership map names a file that is not a production file: ' + (($stale | Select-Object -First 10) -join ', '))
foreach ($name in $owners.Keys) {
    Assert ($allowed -ccontains $owners[$name]) "Owner '$($owners[$name])' for $name is not A1..A4."
}

# One owner per paired source, so the two copies cannot drift between agents.
foreach ($pair in @($map.PairedSources)) {
    Assert ($owners.ContainsKey($pair)) "Paired source is not in the map: $pair"
    $built = 'src/DqixDesktop/' + $pair
    Assert ($owners.ContainsKey($built)) "Compiled copy of a paired source is not in the map: $built"
    Assert ($owners[$pair] -ceq $owners[$built]) "Paired source has two owners: $pair ($($owners[$pair]) / $($owners[$built]))"
}

# Any other component that exists at the root and under src\DqixDesktop is a second copy. It must be a
# named pair, owned by one agent, or this fails.
$rootNames = @(Get-ChildItem -LiteralPath $codeRoot -File -Filter '*.cs' | ForEach-Object { $_.Name })
$srcNames = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '..\src\DqixDesktop') -File -Filter '*.cs' | ForEach-Object { $_.Name })
$duplicates = @($rootNames | Where-Object { $srcNames -ccontains $_ })
$unnamed = @($duplicates | Where-Object { @($map.PairedSources) -notcontains $_ })
Assert ($unnamed.Count -eq 0) ('A second copy of a source is not named in the map: ' + ($unnamed -join ', '))

$byOwner = $owners.Values | Group-Object | Sort-Object Name
Write-Host ('Owners: ' + (($byOwner | ForEach-Object { "$($_.Name)=$($_.Count)" }) -join ' '))
Write-Host "PASS: $($checks) ownership checks; $($set.Count) production files, one owner each; $(@($map.PairedSources).Count) paired sources with one owner per pair"
