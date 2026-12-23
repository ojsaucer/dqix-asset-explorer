[CmdletBinding()] param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$script:checks = 0
function Check([bool]$Value, [string]$Name) { if (!$Value) { throw "FAIL: $Name" }; $script:checks++; Write-Host "PASS: $Name" }

$source = Join-Path $PSScriptRoot '..\src\DqixDesktop\Player\DqixPlayerAnimationCapture.cs'
Add-Type -Path $source
$hash = ('ab' * 32)
$e = New-Object DqixPlayerAnimationEvidence
$e.ArchiveSHA256 = $hash; $e.MemberSHA256 = $hash; $e.ClipName = 'idle'; $e.ClipIndex = 2
$e.SourceSkeletonId = 'player'; $e.TargetSkeletonId = 'player'; $e.SkeletonCompatible = $true
$e.NormalizedTimeRange = New-Object DqixPlayerAnimationTimeRange(0.25, 0.75)
$e.DeterministicFrameSHA256.Add($hash); $e.GifFrameCount = 1
Check ([DqixPlayerAnimationCaptureValidator]::Accepts([DqixPlayerAnimationCaptureValidator]::ValidateEvidence($e))) 'valid evidence accepted'
$e.MemberSHA256 = ('cd' * 32)
$reasons = [DqixPlayerAnimationCaptureValidator]::ValidateEvidence($e)
Check ($reasons -contains 'invalid-deterministic-frame-hash' -eq $false) 'valid evidence hash format retained'
$e.NormalizedTimeRange = New-Object DqixPlayerAnimationTimeRange(0.8, 0.2)
Check (([DqixPlayerAnimationCaptureValidator]::ValidateEvidence($e)) -contains 'invalid-normalized-time-range') 'reversed normalized range rejected'

$r = New-Object DqixPlayerAnimationCaptureRequest
$r.ArchiveSHA256 = $hash; $r.MemberSHA256 = $hash; $r.ClipName = 'idle'; $r.ClipIndex = 2
$r.TargetSkeletonId = 'player'; $r.NormalizedTimeRange = New-Object DqixPlayerAnimationTimeRange(0.25, 0.75); $r.FrameCount = 1
$o = New-Object DqixPlayerAnimationCaptureResult
$o.ArchiveSHA256 = $hash; $o.MemberSHA256 = $hash; $o.ClipName = 'idle'; $o.ClipIndex = 2; $o.TargetSkeletonId = 'player'
$o.NormalizedTimeRange = New-Object DqixPlayerAnimationTimeRange(0.25, 0.75); $o.DeterministicFrameSHA256.Add($hash); $o.GifFrameCount = 1
Check ([DqixPlayerAnimationCaptureValidator]::Accepts([DqixPlayerAnimationCaptureValidator]::ValidateResult($r, $o))) 'matching capture result accepted'
$o.GifFrameCount = 2
Check (([DqixPlayerAnimationCaptureValidator]::ValidateResult($r, $o)) -contains 'gif-frame-count-mismatch') 'GIF frame count mismatch rejected'
Write-Output "PASS: $script:checks player animation capture contract checks"
