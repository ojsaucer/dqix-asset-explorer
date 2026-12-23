[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
Add-Type -Path @((Join-Path $root 'src\DqixDesktop\Player\DqixEquipmentInventoryModel.cs'),(Join-Path $root 'src\DqixDesktop\Player\DqixEquipmentInventoryJson.cs')) -ReferencedAssemblies @('System.Core','System.Web.Extensions')
$tmp=Join-Path $env:TEMP ('dqix-index-'+[Guid]::NewGuid().ToString('N')); New-Item $tmp -ItemType Directory|Out-Null
try {
  $path=Join-Path $tmp 'index.json'
  @{schemaVersion=1;rows=@(@{rowId='sha256:a';displayName='Rusty Sword';candidateKind='trace-only';semantic=@{slot='weapon';status='proven'};runtime=@(@{itemLabel='Rusty Sword';generatedResourcePath='p_w024.nsbmd'});rendering=@{threeDStatus='unknown';nativeSignature='BMD0'};compatibility=@(@{compatible='unknown'});provenance=@(@{type='runtime-trace';claim='captured'});})}|ConvertTo-Json -Depth 8|Set-Content $path -Encoding UTF8
  $model=[DqixEquipmentInventoryJson]::Load($path)
  if($model.Rows.Count -ne 1 -or $model.VisibleRows[0].ResourcePath -ne 'p_w024.nsbmd'){throw 'index row did not load'}
  Write-Host 'Equipment inventory JSON test passed.'
} finally {Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue}
