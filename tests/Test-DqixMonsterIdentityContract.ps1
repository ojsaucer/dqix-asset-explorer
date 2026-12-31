[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$hostSource = [IO.File]::ReadAllText((Join-Path $repo 'src\DqixAvalonia\Views\MonsterWorkflowNativeHost.cs'))
$checks = 0
function Assert([bool]$ok,[string]$label) { if (!$ok) { throw "FAIL: $label" }; $script:checks++; Write-Host "PASS: $label" }
function Body([string]$text,[string]$signature) {
    $start=$text.IndexOf($signature,[StringComparison]::Ordinal)
    if($start -lt 0){throw "Method not found: $signature"}
    $open=$text.IndexOf('{',$start);$depth=0
    for($i=$open;$i -lt $text.Length;$i++){if($text[$i] -eq '{'){$depth++}elseif($text[$i] -eq '}'){$depth--;if($depth -eq 0){return $text.Substring($open,$i-$open+1)}}}
    throw "Unclosed method: $signature"
}
$header=Body $hostSource 'private void UpdateMonsterIdentityHeader()'
$explanation=Body $hostSource 'private string ExplainMonsterDuplicate('
Assert ($header.Contains('Bestiary #') -and $header.Contains('Level ') -and $header.Contains('Model ID ')) 'header shows bestiary number, level, and model id'
Assert ($header.Contains('Bestiary unknown') -and $header.Contains('Level unknown') -and $header.Contains('Model ID unknown')) 'missing header values use explicit unknown labels'
Assert ($header.Contains('entity.BestiaryNumber is > 0') -and $header.Contains('Variant (bestiary unknown)')) 'zero sentinel never displays as bestiary #000'
Assert ($header.Contains('SharedModelMonsterNumbers') -and $header.Contains('SameBestiaryMonsterNumbers')) 'marker rules come from the verified relationship lists'
Assert ($header.Contains('ToolTip.SetTip(_variantMarker, ExplainMonsterDuplicate(entity, sharedModel))')) 'marker explanation is available on hover'
Assert ($explanation.Contains('does not establish why they repeat') -and $explanation.Contains('does not say why these records are separate')) 'unknown duplicate reasons are stated without invented distinctions'
Write-Host "RESULT: $checks focused monster-identity contract checks passed."
