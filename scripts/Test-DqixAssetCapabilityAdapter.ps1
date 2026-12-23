[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
Add-Type -Path @(
    (Join-Path $root 'src\DqixDesktop\Core\DqixAssetCapability.cs'),
    (Join-Path $root 'src\DqixDesktop\Core\DqixAssetCapabilityAdapter.cs')
)
function Assert([string]$Name,[bool]$Condition){ if(!$Condition){ throw "FAIL: $Name" } }

$ready=[DqixAssetCapabilityAdapter]::FromStatus('m1','hash','model','MDL','ready','loaded')
Assert 'ready maps viewable' ($ready.PreviewStatus -eq [DqixAssetPreviewStatus]::Viewable)
Assert 'ready retains identity' ($ready.AssetId -eq 'm1' -and $ready.SourceHash -eq 'hash')

$metadata=[DqixAssetCapabilityAdapter]::FromStatus('a1','hash','audio','SDAT','metadata only','recognized signature')
Assert 'metadata maps metadata only' ($metadata.PreviewStatus -eq [DqixAssetPreviewStatus]::MetadataOnly)

$assembly=[DqixAssetCapabilityAdapter]::FromStatus('p1','hash','player-part','GP2','runtime assembly required','parts need composition')
Assert 'assembly maps assembly required' ($assembly.PreviewStatus -eq [DqixAssetPreviewStatus]::AssemblyRequired)

$reasons=@{
    'missing geometry'='missing-geometry'
    'invalid geometry'='invalid-geometry'
    'missing texture'='missing-texture'
    'unsupported material'='unsupported-material'
    'missing animation binding'='missing-animation-binding'
    'converter failure'='converter-failure'
}
foreach($entry in $reasons.GetEnumerator()) {
    Assert "reason $($entry.Key)" ([DqixAssetCapabilityAdapter]::MapStatus('model',$entry.Key) -eq $entry.Value)
}

$failure=[DqixAssetCapabilityAdapter]::FromException('m2','hash','model','MDL',[System.IO.InvalidDataException]::new('corrupt input'),'decode failed')
Assert 'exception maps corrupt input' ($failure.ReasonCode -eq 'corrupt-input')
Assert 'exception remains unsupported' ($failure.PreviewStatus -eq [DqixAssetPreviewStatus]::Unsupported)
Assert 'unknown reason rejected' (![DqixAssetCapabilityAdapter]::IsSupportedReason('not-a-reason'))
Write-Host 'Asset capability adapter test passed.'
