[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$ManifestPath,
    [switch]$VerifyReferencedFiles
)
$ErrorActionPreference = 'Stop'
$path = (Resolve-Path -LiteralPath $ManifestPath).Path
$m = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
function Assert([bool]$Condition, [string]$Message) { if (!$Condition) { throw "FAIL: $Message" } }
Assert ($m.schemaVersion -eq 1) 'schema version'
Assert ($m.kind -eq 'bounded-dqix-player-equipment-sample-manifest') 'manifest kind'
Assert (@($m.samples).Count -eq 2) 'exactly two samples'
Assert ($m.skeletonStatus -eq 'unknown') 'manifest skeleton status'
Assert ($m.runtimeEvidence.sha256 -match '^[0-9a-fA-F]{64}$') 'runtime evidence hash'
foreach ($sample in @($m.samples)) {
    Assert ($sample.kind -eq 'Sword' -or $sample.kind -eq 'Shield') 'sample kind'
    Assert ($sample.status -eq 'accepted' -or $sample.status -eq 'rejected') 'sample status'
    Assert ($sample.semanticStatus -eq 'unknown') 'semantic status remains unknown'
    Assert ($sample.skeletonStatus -eq 'unknown') 'skeleton status remains unknown'
    Assert ($sample.source.archiveSHA256 -match '^[0-9a-fA-F]{64}$') 'source hash'
    Assert ($sample.source.sourceSHA256 -match '^[0-9a-fA-F]{64}$') 'source member hash'
    Assert ($sample.member.memberSHA256 -match '^[0-9a-fA-F]{64}$') 'member hash'
    Assert ($sample.dae.daeSHA256 -match '^[0-9a-fA-F]{64}$') 'DAE hash'
    Assert (@($sample.transform.translation).Count -eq 3) 'translation transform'
    Assert (@($sample.transform.rotationDegrees).Count -eq 3) 'rotation transform'
    Assert (@($sample.transform.scale).Count -eq 3) 'scale transform'
    foreach ($v in @($sample.transform.scale)) { Assert ([double]$v -ne 0) 'non-zero scale' }
    Assert ($sample.provenance.sourceManifestSHA256 -match '^[0-9a-fA-F]{64}$') 'source manifest provenance hash'
    if ($VerifyReferencedFiles -and $sample.status -eq 'accepted') {
        Assert (Test-Path -LiteralPath $sample.dae.path -PathType Leaf) 'DAE path exists'
        Assert ((Get-FileHash -LiteralPath $sample.dae.path -Algorithm SHA256).Hash -ieq $sample.dae.daeSHA256) 'DAE hash matches'
    }
}
Write-Output "Dqix player sample manifest passed: $path"
