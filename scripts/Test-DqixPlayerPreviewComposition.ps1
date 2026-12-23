<#
.SYNOPSIS
Player preview composition test: evidence -> compatible parts -> preview config -> scene.
#>
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
function Assert([string]$Name,[bool]$Condition){ if(!$Condition){ throw "FAIL: $Name" } }
$files=@('DqixPlayerAssemblyEvidence.cs','DqixPlayerPreview.cs','DqixAssetCapability.cs')
foreach ($f in $files){ if(!(Test-Path -LiteralPath (Join-Path $root $f)) -and @(Get-ChildItem -LiteralPath (Join-Path $root 'src\DqixDesktop') -Recurse -File -Filter $f -ErrorAction SilentlyContinue).Count -eq 0){ throw "Missing $f" } }
Add-Type -Path ($files | ForEach-Object { $n=$_; $dqixHit=@(Get-ChildItem -LiteralPath (Join-Path $root 'src\DqixDesktop') -Recurse -File -Filter $n -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $root $n } }) -ReferencedAssemblies @('System.Core')

$ev=[DqixPlayerAssemblyEvidence]::new()
$ev.ManifestId='m1'; $ev.Provenance='test'; $ev.Confidence='high'
$p1=[DqixPlayerAssemblyPart]::Create('p1','h1','a.gp2','sk1')
$p2=[DqixPlayerAssemblyPart]::Create('p2','h2','b.gp2','sk2')
$ev.Parts.Add($p1); $ev.Parts.Add($p2)
$c1=[DqixPlayerAssemblyCompatibility]::new(); $c1.SourceSkeletonId='sk1'; $c1.TargetSkeletonId='sk1'; $c1.Compatible=$true
$ev.Compatibility.Add($c1)

$compat=[DqixPlayerAssemblyValidator]::CompatibleParts($ev,'sk1')
Assert 'compatible parts' ($compat.Count -eq 1 -and $compat[0] -eq 'p1')

$cfg=[DqixPlayerAssemblyValidator]::BuildPreviewConfiguration($ev,'sk1',$compat,'clip1')
Assert 'config parts' ($cfg.Parts.Count -eq 1 -and $cfg.Parts[0].PartId -eq 'p1')
Assert 'config use animation' ($cfg.UseAnimation -eq $true -and $cfg.AnimationClipId -eq 'clip1')

$delegate=[Func[string,string,bool]]{ param($a,$b) $true }
$scene=[DqixPlayerPreviewValidator]::Compose($cfg,$delegate)
Assert 'accepted part' ($scene.AcceptedParts.Count -eq 1 -and $scene.AcceptedParts[0] -eq 'p1')
Assert 'no rejected' ($scene.RejectedParts.Count -eq 0)
Assert 'animation accepted' ($scene.AcceptedAnimations.Count -eq 1 -and $scene.AcceptedAnimations[0] -eq 'clip1')
Assert 'rest pose ready' ($scene.RestPoseStatus -eq 'rest-pose-ready')
Assert 'capture frame' ($scene.CaptureFrame() -eq 'frame:p1')

$badCfg=[DqixPlayerPreviewConfiguration]::new()
$badCfg.TargetSkeletonId='sk1'; $badCfg.UseAnimation=$false
$bb=[DqixPlayerPreviewPartBinding]::new(); $bb.PartId='bad'; $bb.ScaleX=0
$badCfg.Parts.Add($bb)
$badScene=[DqixPlayerPreviewValidator]::Compose($badCfg,$delegate)
Assert 'rejected part' ($badScene.RejectedParts.Count -eq 1 -and $badScene.AcceptedParts.Count -eq 0)
Assert 'rest pose none' ($badScene.RestPoseStatus -eq 'no-accepted-parts')

$noAnimCfg=[DqixPlayerPreviewConfiguration]::new()
$noAnimCfg.TargetSkeletonId='sk1'; $noAnimCfg.AnimationClipId='clip1'; $noAnimCfg.UseAnimation=$false
$nb=[DqixPlayerPreviewPartBinding]::new(); $nb.PartId='p1'; $noAnimCfg.Parts.Add($nb)
$noAnimScene=[DqixPlayerPreviewValidator]::Compose($noAnimCfg,$delegate)
Assert 'animation not accepted' ($noAnimScene.AcceptedAnimations.Count -eq 0)

Write-Host "Player preview composition test passed."