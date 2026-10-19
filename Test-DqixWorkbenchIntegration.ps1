<#
.SYNOPSIS
Cross-module integration smoke test (Q1).
#>
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'DqixPortableProject.ps1')
. (Join-Path $PSScriptRoot 'DqixDiagnostics.ps1')
. (Join-Path $PSScriptRoot 'DqixResearchStore.ps1')
. (Join-Path $PSScriptRoot 'DqixPreparationCache.ps1')
. (Join-Path $PSScriptRoot 'DqixBrowserShellModel.ps1')

$checks=0
function Assert([bool]$Ok,[string]$Message){ if(!$Ok){ throw "FAIL: $Message" }; $script:checks++ }

$tmp=Join-Path $env:TEMP ("dqixint_"+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tmp | Out-Null
try {
    # portable root + project
    $root=Join-Path $tmp 'portable'
    New-DqixPortableRoot -Path $root | Out-Null
    $pid2=New-DqixProject -Root $root -DisplayName 'Integration'
    Assert ($pid2.Length -gt 0) 'project creation'
    $projDir=Join-Path $root "projects\$pid2"

    # diagnostics writes under portable root
    $rec=Write-DqixDiagnostic -PortableRoot $root -Stage 'runtime' -Message 'integration test failure at C:\secret\file.txt'
    Assert (Test-Path (Join-Path $root $rec.logPath)) 'diagnostic missing'
    $diagObj=Get-Content (Join-Path $root $rec.logPath) -Raw | ConvertFrom-Json
    Assert (-not ($diagObj.redactedSummary -match 'secret')) 'diagnostic not redacted'

    # research store persists under project research dir
    $store=[DqixResearchStore]::Create()
    $pin=[DqixResearchStore+CodeReference]::new()
    $pin.repository='synthetic/fixture';$pin.commit=('a'*40);$pin.region='USA';$pin.module='overlay_14';$pin.address='0x02100000'
    $entity=[DqixResearchStore+Entity]::new()
    $entity.id='asset:synthetic';$entity.type='asset';$entity.label='Synthetic fixture asset'
    [DqixResearchStore]::AddEntity($store,$entity) | Out-Null
    $claim=[DqixResearchStore+Claim]::new()
    $claim.id='claim:int';$claim.entityId='asset:synthetic';$claim.state='Hypothesis';$claim.author='tester'
    $claim.rationale='Synthetic integration claim; no proof';$claim.createdAt='2026-10-19T00:00:00.0000000+00:00';$claim.updatedAt=$claim.createdAt;$claim.sourcePin=$pin
    [DqixResearchStore]::AddClaim($store,$claim) | Out-Null
    $researchDir=Join-Path $projDir 'research'
    New-Item -ItemType Directory -Path $researchDir -Force | Out-Null
    $jsonPath=Join-Path $researchDir 'research.json'
    # Durable project research is written only through the leased writer, never ExportJson.
    $lease=[DqixPortableProject]::AcquireLock($projDir)
    try {
        [DqixPortableProject]::WriteResearchJson($lease,'research\research.json',[DqixResearchStore]::ExportJson($store),[Action[string]]{param($json) [DqixResearchStore]::ValidateWritableJson($json)},$null,$false) | Out-Null
    } finally { $lease.Dispose() }
    Assert (Test-Path $jsonPath) 'research export missing'
    $store2=[DqixResearchStore]::FromJson((Get-Content $jsonPath -Raw))
    Assert ($store2.claims.Count -eq 1) 'research round-trip'

    # cache receipt under project generated dir
    $cache=New-DqixPreparationCache -Root $projDir
    $receipt=New-Object DqixPreparationStageReceipt
    $receipt.Stage='discovery';$receipt.SourceHash='s';$receipt.DependencyVersion='d';$receipt.ToolVersion='t';$receipt.Validated=$true
    $cachePath=Join-Path $projDir 'generated\receipt.json'
    $cache.WriteReceipt($receipt,$cachePath)
    Assert (Test-Path $cachePath) 'cache receipt missing'

    # browser shell model state survives mode switch
    $shell=[DqixBrowserShellModel]::Create()
    $shell.Query='integration query'
    $shell.SetMode('Research')
    Assert ($shell.Query -eq 'integration query') 'shell query not preserved'
    $g=$shell.BeginBackgroundOperation()
    [void]$shell.NextGeneration()
    Assert (-not $shell.AcceptResult($g)) 'stale result accepted'

    # path containment across portable root
    Assert (Test-DqixPortablePath -Root $root -RelativePath 'projects\x.txt') 'valid path rejected'
    Assert (-not (Test-DqixPortablePath -Root $root -RelativePath '..\escape.txt')) 'traversal accepted'

    Write-Host "PASS: $checks checks"
} finally {
    Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue
}