<#
.SYNOPSIS
Compares JavaScriptSerializer (Windows PowerShell 5.1) with the ported DqixJsonSerializer on real
receipt files, and on one payload that carries a date.
.DESCRIPTION
For each input: the old serializer deserializes and serializes to old_<name>.json, the ported one
does the same to new_<name>.json. A Python check then compares the two texts and the parsed values.
Run from anywhere; paths are resolved from this script's folder.
#>
[CmdletBinding()]
param(
    [string]$Workspace,
    [string]$Out
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Web.Extensions
if (!$Workspace) { $Workspace = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../DQIX_DATA/a5bbe96f69256d97')) }
if (!$Out) { $Out = Join-Path $env:TEMP 'dqix-json-compare' }
if (!$Workspace) { $Workspace = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../DQIX_DATA/a5bbe96f69256d97')) }
if (!$Out) { $Out = Join-Path $env:TEMP 'dqix-json-compare' }
New-Item -ItemType Directory -Force -Path $Out | Out-Null

$build = Join-Path $PSScriptRoot 'JsonCompare\bin\Release\net5.0-windows\JsonCompare.exe'
if (!(Test-Path -LiteralPath $build)) {
    throw "Build JsonCompare first: dotnet build porting\winforms-probe\JsonCompare -c Release -p:TargetFramework=net5.0-windows"
}

$scope = Join-Path $Workspace 'b-50987fd22d0f-35e64eab'
$inputs = [ordered]@{
    'checkpoint'         = Join-Path $scope 'checkpoint\viewer-checkpoint.json'
    'prepared-workspace' = Join-Path $Workspace 'prepared-workspace.json'
    'stage-extraction'   = Join-Path $scope 'stage-extraction.json'
    'font-manifest'      = Join-Path $scope 'FONT_MASK_LIBRARY/manifest.json'
    'dates'              = $null
}
$dateFile = Join-Path $Out 'dates.json'
[IO.File]::WriteAllText($dateFile, '{"When":"/Date(1700000000000)/","Number":1.5,"Whole":12,"Text":"a\/b","Flag":true,"Nothing":null,"List":[1,"two"]}')
$inputs['dates'] = $dateFile

$serializer = New-Object System.Web.Script.Serialization.JavaScriptSerializer
$serializer.MaxJsonLength = [int]::MaxValue
$results = @()
foreach ($name in $inputs.Keys) {
    $path = $inputs[$name]
    if (!(Test-Path -LiteralPath $path)) { $results += "$name SKIP missing"; continue }
    $text = [IO.File]::ReadAllText($path)
    $value = $serializer.DeserializeObject($text)
    $old = $serializer.Serialize($value)
    $oldPath = Join-Path $Out ("old_$name.json")
    [IO.File]::WriteAllText($oldPath, $old)
    $newPath = Join-Path $Out ("new_$name.json")
    $line = & $build roundtrip $path $newPath | Select-Object -Last 1
    $results += "$name OLD=$($old.Length) NEW=$([IO.File]::ReadAllText($newPath).Length) $line"
}
$results | ForEach-Object { Write-Output $_ }
Write-Output "outputs in $Out"
