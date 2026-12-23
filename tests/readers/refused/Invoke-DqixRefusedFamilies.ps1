# Read-only pass over the refused data-table families. It ranks them by occurrences in the census,
# reads the four proved families from the retail ROM and writes CSV/JSON. Nothing is written to the
# ROM or a prepared workspace.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Rom,
    [string]$Census = (Join-Path $env:TEMP 'a03-census-v3\census.csv'),
    [string]$Out = (Join-Path $env:TEMP 'a03-refused')
)
$ErrorActionPreference = 'Stop'
Add-Type -Path @(
    (Join-Path $PSScriptRoot '..\..\..\src\DqixDesktop\Export\DqixExportRules.cs'),
    (Join-Path $PSScriptRoot '..\..\..\src\DqixDesktop\Containers\DqixGpcVerifier.cs'),
    (Join-Path $PSScriptRoot 'DqixRefusedFamilies.cs')
) -ReferencedAssemblies @('System.Core', 'System.Web.Extensions') -ErrorAction Stop
$romPath = (Resolve-Path $Rom).Path
$censusPath = (Resolve-Path $Census).Path
$summary = [DqixRefusedFamilies]::Run($romPath, $censusPath, $Out)
$s = Get-Content -LiteralPath $summary -Raw | ConvertFrom-Json
Write-Host ('summary: ' + $summary)
Write-Host ('rows ' + $s.Rows + ' itemexpl ' + $s.ItemExplanations + ' place2 ' + $s.ItemPlace2Records + ' drop2 ' + $s.ItemDrop2Records + ' item_tmn ' + $s.ItemTmnRecords)
foreach ($t in $s.Ranking) {
    $outcome = $t.Outcome
    Write-Host ('  ' + $t.Occurrences + '  ' + $t.Family + '  proved=' + $outcome.Proved + ' records=' + $outcome.Records + ' ' + $outcome.Reason)
}
