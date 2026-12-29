[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$AnalysisJson,
    [Parameter(Mandatory = $true)][string]$ApiculaReviewCsv,
    [Parameter(Mandatory = $true)][string]$OutputJson
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$analysis = Get-Content -LiteralPath $AnalysisJson -Raw -Encoding UTF8 | ConvertFrom-Json
$review = @(Import-Csv -LiteralPath $ApiculaReviewCsv)
$items = New-Object 'System.Collections.Generic.List[object]'
foreach ($candidate in $analysis.nativeOnlySemanticRows) {
    $rows = @($review | Where-Object { $_.OriginalId -ceq [string]$candidate.originalId })
    $items.Add([ordered]@{ source=$candidate.source; texture=$candidate.texture; palette=$candidate.palette; originalId=$candidate.originalId; nativePng=$candidate.png; apiculaReview=@($rows | ForEach-Object { $_.Reason }) })
}
$result = [ordered]@{ schemaVersion=1; kind='dqix-candidate-missing-reference-reasons'; nativeOnlyRows=$items.Count; rows=$items.ToArray() }
$parent = Split-Path -Parent $OutputJson
[void][IO.Directory]::CreateDirectory($parent)
$result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $OutputJson -Encoding UTF8
$result | ConvertTo-Json -Depth 8
