# Read-only equipment stats table exporter. It reads the retail ROM through the census offsets and
# writes only to -Out. Probe mode prints the head words and stride evidence and writes no table.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$RomPath,
    [string]$Census = (Join-Path $env:TEMP 'a03-census-v3\census.csv'),
    [string]$Out = (Join-Path $env:TEMP 'a03-tables\equipment'),
    [switch]$Probe
)

$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $PSScriptRoot 'DqixEquipmentTable.cs') -ReferencedAssemblies @('System.Core', 'System.Web.Extensions') -ErrorAction Stop

if (-not (Test-Path -LiteralPath $Out)) { New-Item -ItemType Directory -Path $Out -Force | Out-Null }
if ($Probe) {
    $path = [DqixEquipmentTable]::Probe((Resolve-Path $RomPath).Path, (Resolve-Path $Census).Path, $Out)
    Write-Host ('probe: ' + $path)
    Get-Content -LiteralPath $path
    exit 0
}
$summary = [DqixEquipmentTable]::Run((Resolve-Path $RomPath).Path, (Resolve-Path $Census).Path, (Resolve-Path $Out).Path)
Write-Host ('summary: ' + $summary)
Get-Content -LiteralPath $summary -Raw
