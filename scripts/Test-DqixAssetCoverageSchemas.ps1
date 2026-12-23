<#
.SYNOPSIS
Synthetic asset coverage schema test (Worker A-F foundations).
#>
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
function Assert([string]$Name,[bool]$Condition){ if(!$Condition){ throw "FAIL: $Name" } }
$root=Split-Path -Parent $PSScriptRoot
$files=@(
  'DqixAssetCapability.cs',
  'DqixAudioInventory.cs','DqixExportRules.cs',
  'DqixPlayerAssemblyEvidence.cs',
  'DqixPlayerPreview.cs',
  'DqixAssetCoverage.cs'
)
foreach ($f in $files) {
    if (!(Test-Path -LiteralPath (Join-Path $root $f)) -and @(Get-ChildItem -LiteralPath (Join-Path $root 'src\DqixDesktop') -Recurse -File -Filter $f -ErrorAction SilentlyContinue).Count -eq 0) { throw "Missing $f" }
}
Add-Type -Path ($files | ForEach-Object { $n=$_; $dqixHit=@(Get-ChildItem -LiteralPath (Join-Path $root 'src\DqixDesktop') -Recurse -File -Filter $n -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $root $n } }) -ReferencedAssemblies @('System.Core')
# Worker A
$cap=[DqixAssetCapability]::Create('asset1','hash1','model','MDL')
$cap.PreviewStatus=[DqixAssetPreviewStatus]::Unsupported
$cap.ReasonCode=[DqixAssetCapabilityReasonCodes]::MissingGeometry
Assert 'unsupported not viewable' ($cap.IsViewable -eq $false)
Assert 'normalize reason' ([DqixAssetCapability]::NormalizeReason('missing texture here') -eq [DqixAssetCapabilityReasonCodes]::MissingTexture)
Assert 'reason catalog' ([DqixAssetCapability]::AllReasonCodes().Count -ge 8)
# Worker B
$audio=[DqixAudioInventory]::Create('a1','h1','SDAT','bank')
$audio.IsBank=$true
$res=[DqixAudioPreviewResult]::Failure('unsupported','no decoder')
Assert 'audio failure' ($res.Success -eq $false)
Assert 'audio disposed' ($res.Disposed -eq $true)
# Worker C
$part=[DqixPlayerAssemblyPart]::Create('p1','h2','chara_pc.gp2','sk1')
$ev=[DqixPlayerAssemblyEvidence]::new()
$ev.Parts.Add($part)
Assert 'find part' ($ev.FindPart('p1') -ne $null)
# Worker D
$cfg=[DqixPlayerPreviewConfiguration]::new()
$cfg.TargetSkeletonId='sk1'
$binding=[DqixPlayerPreviewPartBinding]::new()
$binding.PartId='p1'
$cfg.Parts.Add($binding)
$scene=[DqixPlayerPreviewScene]::new($cfg)
$scene.AcceptPart('p1')
Assert 'accepted part' ($scene.AcceptedParts.Count -eq 1)
$scene.RejectPart('p2','missing-geometry','no geom')
Assert 'rejected part' ($scene.RejectedParts.Count -eq 1)
# Player assembly validator
$assembly=[DqixPlayerAssemblyEvidence]::new()
$assembly.ManifestId='m1'
$assembly.Parts.Add([DqixPlayerAssemblyPart]::Create('p1','h','a','sk1'))
$compat=[DqixPlayerAssemblyCompatibility]::new()
$compat.SourceSkeletonId='sk1'; $compat.TargetSkeletonId='sk1'; $compat.Compatible=$true
$assembly.Compatibility.Add($compat)
$compatible=[DqixPlayerAssemblyValidator]::CompatibleParts($assembly,'sk1')
Assert 'compatible parts found' ($compatible.Count -eq 1)
$previewCfg=[DqixPlayerAssemblyValidator]::BuildPreviewConfiguration($assembly,'sk1',@('p1'),'clip1')
Assert 'preview config parts' ($previewCfg.Parts.Count -eq 1)
$delegate=[Func[string,string,bool]]{ param($a,$b) $true }
$previewScene=[DqixPlayerPreviewValidator]::Compose($previewCfg,$delegate)
Assert 'preview scene accepted' ($previewScene.AcceptedParts.Count -ge 1)

# Worker F
$report=[DqixAssetCoverageReport]::new()
$report.AddRow('model','MDL','Unsupported','missing-geometry',3)
$report.Counts.Unsupported=3
$report.Counts.Total=3
Assert 'coverage accounted' ($report.Counts.Accounted -eq 3)
$coverageInput=[Collections.Generic.List[DqixAssetCapability]]::new()
$coverageInput.Add([DqixAssetCapability]::FromFailure('m1','h','model','MDL','missing-geometry','none','synthetic','candidate'))
$assemblyRequired=[DqixAssetCapability]::Create('p1','h','player-part','GP2')
$assemblyRequired.PreviewStatus=[DqixAssetPreviewStatus]::AssemblyRequired
$assemblyRequired.ReasonCode='runtime-assembly-required'
$coverageInput.Add($assemblyRequired)
$coverage=[DqixAssetCoverageAccumulator]::Build($coverageInput,'synthetic')
Assert 'coverage preserves every row' ($coverage.Counts.Total -eq 2 -and $coverage.Rows.Count -eq 2)
Assert 'coverage counts unsupported' ($coverage.Counts.Unsupported -eq 1)
Assert 'coverage counts assembly required' ($coverage.Counts.AssemblyRequired -eq 1)
# Audio scanner
$bytes=[Text.Encoding]::ASCII.GetBytes("SDATxxxxSWAV")
$scanned=[DqixAudioInventoryScanner]::Scan($bytes,'hash')
Assert 'audio scanner found rows' ($scanned.Count -ge 2)
Assert 'audio scanner metadata only' ($scanned[0].PreviewStatus -eq [DqixAudioPreviewStatus]::MetadataOnly)

# Bounded PCM WAV validation/playback contract. Validation is synthetic and
# does not require an audio device.
$wav=New-Object byte[] 48
[Text.Encoding]::ASCII.GetBytes('RIFF').CopyTo($wav,0)
[BitConverter]::GetBytes([int]40).CopyTo($wav,4)
[Text.Encoding]::ASCII.GetBytes('WAVEfmt ').CopyTo($wav,8)
[BitConverter]::GetBytes([int]16).CopyTo($wav,16)
[BitConverter]::GetBytes([int16]1).CopyTo($wav,20)
[BitConverter]::GetBytes([int16]1).CopyTo($wav,22)
[BitConverter]::GetBytes([int]8000).CopyTo($wav,24)
[BitConverter]::GetBytes([int]8000).CopyTo($wav,28)
[BitConverter]::GetBytes([int16]1).CopyTo($wav,32)
[BitConverter]::GetBytes([int16]8).CopyTo($wav,34)
[Text.Encoding]::ASCII.GetBytes('data').CopyTo($wav,36)
[BitConverter]::GetBytes([int]4).CopyTo($wav,40)
$wavResult=[DqixAudioPreviewSession]::ValidatePcmWav($wav)
Assert 'valid PCM WAV accepted' ($wavResult.Success)
Assert 'PCM WAV metadata read' ($wavResult.SampleRate -eq 8000 -and $wavResult.Channels -eq 1)
$badWav=[DqixAudioPreviewSession]::ValidatePcmWav([Text.Encoding]::ASCII.GetBytes('not wav'))
Assert 'corrupt WAV rejected' (!$badWav.Success -and $badWav.ReasonCode -eq 'corrupt-input')
# Pause is a real device call now, so with nothing playing it is refused by name rather than being
# reported as an unsupported operation.
$session=[DqixAudioPreviewSession]::new()
$pause=$session.Pause()
Assert 'pause with nothing playing is refused by name' (!$pause.Success -and $pause.ReasonCode -eq 'not-playing')
Assert 'a fresh session is idle' ($session.State -eq 'idle')
$session.Dispose()
Assert 'audio session disposed' ($session.IsDisposed)

Write-Host "Asset coverage schema test passed."
