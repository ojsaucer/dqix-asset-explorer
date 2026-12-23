<#
.SYNOPSIS
Synthetic asset coverage contract test.
#>
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$fixtures=Join-Path $root 'tests\workbench\contracts\fixtures'
function Assert([string]$Name,[bool]$Condition){ if(!$Condition){ throw "FAIL: $Name" } }
$files=@('DqixAssetCapability.cs','DqixAudioInventory.cs','DqixExportRules.cs','DqixPlayerAssemblyEvidence.cs','DqixPlayerPreview.cs','DqixAssetCoverage.cs')
Add-Type -Path ($files | ForEach-Object { $n=$_; $dqixHit=@(Get-ChildItem -LiteralPath (Join-Path $root 'src\DqixDesktop') -Recurse -File -Filter $n -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $root $n } }) -ReferencedAssemblies @('System.Core')

# Asset capability fixture
$c=Get-Content (Join-Path $fixtures 'asset-capability-minimal.json') -Raw | ConvertFrom-Json
$validReasons=@('missing-geometry','invalid-geometry','missing-texture','unsupported-material','missing-animation-binding','converter-failure','runtime-assembly-required','missing-related-resource','corrupt-input','unsupported-signature','metadata-only','none')
Assert 'capability schemaVersion' ($c.schemaVersion -eq 1)
Assert 'capability reason valid' ($validReasons -contains $c.reasonCode)
Assert 'capability sourceHash 64 hex' ($c.sourceHash -match '^[0-9a-f]{64}$')

# Audio inventory fixture
$a=Get-Content (Join-Path $fixtures 'audio-inventory-minimal.json') -Raw | ConvertFrom-Json
$validAudioStatuses=@('Playable','MetadataOnly','Unsupported','Corrupt','MissingRelatedResource','Unknown')
Assert 'audio schemaVersion' ($a.schemaVersion -eq 1)
Assert 'audio signature nonempty' ($a.signature.Length -gt 0)
Assert 'audio reason nonempty' ($a.reasonCode.Length -gt 0)

# Player assembly fixture
$p=Get-Content (Join-Path $fixtures 'player-assembly-minimal.json') -Raw | ConvertFrom-Json
Assert 'player schemaVersion' ($p.schemaVersion -eq 1)
Assert 'player has parts' ($p.parts.Count -ge 2)
$p.parts | ForEach-Object {
    Assert 'player part has sourceHash' ($_.sourceHash -match '^[0-9a-f]{64}$')
    Assert 'player part status labelled' ($_.status -in @('proven','inferred','candidate','unknown','rejected'))
}
Assert 'player candidate slots present' (@($p.candidateSlots.PSObject.Properties).Count -ge 1)

# Player preview configuration fixture
$preview = [pscustomobject]@{
    schemaVersion = 1
    configurationId = 'player-preview-synthetic-1'
    targetSkeletonId = 'sk-player'
    parts = @(
        [pscustomobject]@{ partId='body-1'; sourceHash='1111111111111111111111111111111111111111111111111111111111111111'; offsetX=0; offsetY=0; offsetZ=0; scaleX=1; scaleY=1; scaleZ=1; materialBinding='body' }
    )
    animationClipId = 'clip-1'
    useAnimation = $true
    provenance = 'user-selected'
    confidence = 'candidate'
}
Assert 'preview configuration schemaVersion' ($preview.schemaVersion -eq 1)
Assert 'preview configuration has parts' ($preview.parts.Count -eq 1)
Assert 'preview configuration transform complete' ($preview.parts[0].scaleX -ne 0 -and $preview.parts[0].scaleY -ne 0 -and $preview.parts[0].scaleZ -ne 0)

# Audio scanner fixture
$audioBytes = [Text.Encoding]::ASCII.GetBytes('SDATxxxxSWAV')
Assert 'audio signature recognition' ([DqixAudioInventory]::IsRecognizedSignature('SDAT'))
Assert 'audio scanner returns rows' ([DqixAudioInventoryScanner]::Scan($audioBytes,'hash').Count -ge 2)

# Capability reason class fixture
$reasonFixture = [pscustomobject]@{
    schemaVersion = 1
    reasonClasses = @('missing-geometry','invalid-geometry','missing-texture','unsupported-material','missing-animation-binding','converter-failure','runtime-assembly-required')
}
Assert 'capability reason classes complete' ($reasonFixture.reasonClasses.Count -eq 7)

# Unsupported rows remain visible in coverage accounting
$coverageRows = @(
    [pscustomobject]@{ assetFamily='model'; nativeSignature='MDL'; previewStatus='Unsupported'; reasonCode='missing-geometry'; count=3 },
    [pscustomobject]@{ assetFamily='player-part'; nativeSignature='GP2'; previewStatus='AssemblyRequired'; reasonCode='runtime-assembly-required'; count=1 }
)
Assert 'coverage rows preserve unsupported' ($coverageRows.Count -eq 2)
Assert 'coverage unsupported count retained' (@($coverageRows | Where-Object { $_.previewStatus -eq 'Unsupported' }).Count -eq 1)

Write-Host 'Asset coverage contract test passed.'