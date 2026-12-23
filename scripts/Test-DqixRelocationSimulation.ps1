<#
.SYNOPSIS
Synthetic project relocation simulation (portable root A -> B).
#>
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'DqixPortableProject.ps1')
. (Join-Path $PSScriptRoot 'DqixResearchStore.ps1')
. (Join-Path $PSScriptRoot 'DqixPreparationCache.ps1')
. (Join-Path $PSScriptRoot 'DqixDiagnostics.ps1')

$checks=0
function Assert([bool]$Ok,[string]$Message){ if(!$Ok){ throw "FAIL: $Message" }; $script:checks++ }

$tmp=Join-Path $env:TEMP ("dqixreloc " + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tmp | Out-Null
try {
    # 1. Create portable root A, project, research export, cache receipt.
    $rootA=Join-Path $tmp 'root A'
    $rootAFull=New-DqixPortableRoot -Path $rootA
    Assert (Test-Path -LiteralPath $rootAFull) 'portable root A missing'

    $projectId=New-DqixProject -Root $rootAFull -DisplayName 'Relocation Test'
    Assert ($projectId.Length -gt 0) 'project id missing'
    $projectDirA=Join-Path $rootAFull "projects\$projectId"
    Assert (Test-Path -LiteralPath (Join-Path $projectDirA 'project.json')) 'project.json missing in A'

    # research store + export
    $store=[DqixResearchStore]::Create()
    $pin=New-Object DqixResearchStore+CodeReference
    $pin.repository='synthetic/fixture'; $pin.commit=('a'*40); $pin.region='USA'; $pin.module='overlay_14'; $pin.address='0x02100000'
    $entity=New-Object DqixResearchStore+Entity
    $entity.id='entity:reloc'; $entity.type='asset'; $entity.label='Relocation'
    [DqixResearchStore]::AddEntity($store,$entity) | Out-Null
    $claim=New-Object DqixResearchStore+Claim
    $claim.id='claim:reloc'; $claim.entityId='entity:reloc'; $claim.state='Hypothesis'; $claim.author='tester'
    $claim.rationale='Synthetic relocation claim; no proof'; $claim.createdAt='2026-10-19T00:00:00.0000000+00:00'; $claim.updatedAt=$claim.createdAt; $claim.sourcePin=$pin
    [DqixResearchStore]::AddClaim($store,$claim) | Out-Null

    $researchDirA=Join-Path $projectDirA 'research'
    # Durable project research is written only through the leased writer.
    $leaseA=[DqixPortableProject]::AcquireLock($projectDirA)
    try {
        [void][DqixPortableProject]::WriteResearchJson($leaseA,'research\research.json',[DqixResearchStore]::ExportJson($store),[Action[string]]{param($json) [DqixResearchStore]::ValidateWritableJson($json)},$null,$false)
    } finally { $leaseA.Dispose() }
    $researchPathA=Join-Path $researchDirA 'research.json'
    Assert (Test-Path -LiteralPath $researchPathA) 'research.json missing in A'

    # cache receipt
    $cacheA=New-DqixPreparationCache -Root $rootAFull
    $receipt=New-Object DqixPreparationStageReceipt
    $receipt.Stage='discovery'; $receipt.SourceHash='src-hash'; $receipt.Context='ctx'
    $receipt.DependencyVersion='dep-1'; $receipt.ToolVersion='tool-1'
    $receipt.ResultHash='res-1'; $receipt.Validated=$true
    $receipt.ComputeKey() | Out-Null
    $receiptPathA=Join-Path $projectDirA 'generated\receipt.json'
    $cacheA.WriteReceipt($receipt,$receiptPathA)
    Assert (Test-Path -LiteralPath $receiptPathA) 'receipt missing in A'

    # 2. Copy entire portable root to a new path B (temp dir with spaces).
    $rootB=Join-Path $tmp 'root B with spaces'
    if (Test-Path -LiteralPath $rootB) { Remove-Item -Recurse -Force -LiteralPath $rootB }
    Copy-Item -LiteralPath $rootAFull -Destination $rootB -Recurse -Force
    Assert (Test-Path -LiteralPath $rootB) 'copy to B failed'
    $rootBFull=(Get-Item -LiteralPath $rootB).FullName
    Assert ($rootBFull -ne $rootAFull) 'A and B paths identical'

    # 3. Open project from B.
    $projectDirB=Join-Path $rootBFull "projects\$projectId"
    $pjPath=Join-Path $projectDirB 'project.json'
    Assert (Test-Path -LiteralPath $pjPath) 'project.json missing in B'
    $pjRaw=Get-Content -LiteralPath $pjPath -Raw
    $pj=$pjRaw | ConvertFrom-Json
    Assert ($pj.projectId -eq $projectId) 'projectId mismatch in B'
    Assert ($pj.schemaVersion -eq 1) 'schemaVersion mismatch in B'

    # research JSON round-trips
    $researchPathB=Join-Path $projectDirB 'research\research.json'
    Assert (Test-Path -LiteralPath $researchPathB) 'research.json missing in B'
    $rRaw=Get-Content -LiteralPath $researchPathB -Raw
    $storeB=[DqixResearchStore]::FromJson($rRaw)
    Assert ($storeB -ne $null) 'research FromJson null in B'
    Assert ($storeB.entities.Count -eq 1) 'research entity count mismatch in B'
    Assert ($storeB.entities[0].id -eq 'entity:reloc') 'research entity id mismatch in B'
    Assert ($storeB.claims.Count -eq 1) 'research claim count mismatch in B'
    Assert ($storeB.claims[0].state -eq 'Hypothesis') 'research claim state mismatch in B'
    Assert (Test-DqixResearchPackage -Path $researchPathB) 'research package invalid in B'

    # cache receipt readable
    $receiptPathB=Join-Path $projectDirB 'generated\receipt.json'
    Assert (Test-Path -LiteralPath $receiptPathB) 'receipt missing in B'
    $cacheB=New-DqixPreparationCache -Root $rootBFull
    $receiptB=$cacheB.ReadReceipt($receiptPathB)
    Assert ($receiptB -ne $null) 'receipt not readable in B'
    Assert ($cacheB.IsValidReceipt($receiptB,'src-hash','dep-1','tool-1')) 'receipt invalid in B'
    Assert ($receiptB.CacheKey -eq $receipt.CacheKey) 'receipt cache key mismatch in B'

    # 4. Verify no absolute paths in project.json (portableRootRelative true).
    Assert ($pj.portableRootRelative -eq $true) 'portableRootRelative not true'
    Assert (-not ($pjRaw -match [regex]::Escape($rootAFull))) 'old absolute root leaked into project.json'
    Assert (-not ($pjRaw -match [regex]::Escape($rootBFull))) 'new absolute root leaked into project.json'

    # 5. Verify diagnostics can be written under B.
    $diagRecord=Write-DqixDiagnostic -PortableRoot $rootBFull -Stage 'relocation-simulation' -Message 'diagnostic under B'
    Assert ($diagRecord -ne $null) 'diagnostic not returned'
    $diagPath=Join-Path $rootBFull $diagRecord.logPath
    Assert (Test-Path -LiteralPath $diagPath) 'diagnostic not written under B'

    Write-Host "PASS: $checks checks"
} finally {
    Remove-Item -Recurse -Force -LiteralPath $tmp -ErrorAction SilentlyContinue
}