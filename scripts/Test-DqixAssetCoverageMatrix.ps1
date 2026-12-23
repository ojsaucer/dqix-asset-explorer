[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$tmp=Join-Path $env:TEMP ('dqix-coverage-matrix-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tmp | Out-Null
try {
    $inputPath=Join-Path $tmp 'capabilities.json'
    $matrix=Join-Path $tmp 'matrix.json'
    @(
        [pscustomobject]@{assetFamily='model';nativeSignature='MDL';previewStatus='Viewable';reasonCode='none'}
        [pscustomobject]@{assetFamily='model';nativeSignature='MDL';previewStatus='Unsupported';reasonCode='missing-geometry'}
        [pscustomobject]@{assetFamily='player-part';nativeSignature='GP2';previewStatus='AssemblyRequired';reasonCode='runtime-assembly-required'}
    ) | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $inputPath -Encoding UTF8
    [pscustomobject]@{
        schemaVersion=1; reportId='synthetic'; generatedAt=''; provenance='synthetic'
        families=@([pscustomobject]@{assetFamily='model';nativeSignature='MDL';viewable=0;metadataOnly=0;unsupported=0;corrupted=0;assemblyRequired=0})
        totals=[pscustomobject]@{viewable=0;metadataOnly=0;unsupported=0;corrupted=0;assemblyRequired=0}
    } | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $matrix -Encoding UTF8
    & (Join-Path $PSScriptRoot 'Populate-DqixAssetCoverageMatrix.ps1') -InputPath $inputPath -MatrixPath $matrix
    $result=Get-Content -LiteralPath $matrix -Raw | ConvertFrom-Json
    if($result.totals.viewable -ne 1 -or $result.totals.unsupported -ne 1 -or $result.totals.assemblyRequired -ne 1){ throw 'matrix totals mismatch' }
    if(@($result.families).Count -ne 2){ throw 'new family was not retained' }
    Write-Host 'Asset coverage matrix test passed.'
} finally { Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue }
