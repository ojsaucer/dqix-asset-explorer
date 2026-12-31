# ROM-free regression suite for the Phase 2/6 shared thumbnail identity contract and the
# native thumbnail generator request/result contracts. No ROM, checkpoint, workspace or converter
# is required: the checks cover deterministic master identity, size clamping, master stability
# across display sizes, canonical pose/render text, result defaults and invalid-request refusal.
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ($null -eq ('DqixThumbnailGenerator' -as [type])) { & "$PSScriptRoot\scripts\CompileAll2.ps1" 6>$null }
$checks = 0
function Assert([string]$Name, [bool]$Value) {
    if (-not $Value) { throw "FAIL: $Name" }
    $script:checks++
    Write-Host "PASS: $Name"
}
function New-Hash([string]$Seed) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($Seed))).Replace('-', '').ToLowerInvariant()) }
    finally { $sha.Dispose() }
}
function New-Context([string]$Id, [string]$SourceSeed, [string]$NativeSeed, [string]$InventorySeed) {
    $c = New-Object DqixModelContext
    $c.Id = $Id
    $c.Source = "original.narc"
    $c.OriginalId = $Id
    $c.NativePath = "C:\fixture\$Id.nsbmd"
    $c.SourceSHA256 = New-Hash $SourceSeed
    $c.NativeSHA256 = New-Hash $NativeSeed
    $c.InventorySHA256 = New-Hash $InventorySeed
    return $c
}

# --- Contract constants ---
Assert 'IdentityVersion is dqix-thumbnail-identity-1' ([DqixThumbnailContract]::IdentityVersion -ceq 'dqix-thumbnail-identity-1')
Assert 'MasterStoreVersion is dqix-thumbnail-master-1' ([DqixThumbnailContract]::MasterStoreVersion -ceq 'dqix-thumbnail-master-1')
Assert 'Master size is 256x256' ([DqixThumbnailContract]::MasterWidth -eq 256 -and [DqixThumbnailContract]::MasterHeight -eq 256)
Assert 'Display size bounds are 1..256' ([DqixThumbnailContract]::MinSize -eq 1 -and [DqixThumbnailContract]::MaxSize -eq 256)

# --- Master identity, fingerprint and SHA-256 keys ---
$ctx = New-Context 'ctx-a' 'source-a' 'native-a' 'inventory-a'
$pose = New-Object DqixThumbnailPoseChoice
$render = [DqixThumbnailRenderOptions]::CanonicalMaster()
$master = [DqixThumbnailIdentity]::Master($ctx, $pose, $render)
$lines = @($master.Fingerprint -split "`n")
Assert 'Fingerprint has exactly ten lines' ($lines.Count -eq 10)
Assert 'Fingerprint line 0 is the identity version' ($lines[0] -ceq 'dqix-thumbnail-identity-1')
Assert 'Fingerprint line 1 is the context id' ($lines[1] -ceq 'ctx-a')
Assert 'Fingerprint hashes are lowercase' ($lines[2] -ceq ('source=' + $ctx.SourceSHA256) -and $lines[3] -ceq ('native=' + $ctx.NativeSHA256) -and $lines[4] -ceq ('inventory=' + $ctx.InventorySHA256) -and $lines[5] -ceq ('converter=' + ([DqixModelResources]::ConverterSHA256).ToLowerInvariant()))
Assert 'Fingerprint line 6 carries the geometry version' ($lines[6] -ceq ('geometry=' + [DqixModelGeometry]::Version))
Assert 'Fingerprint last line is size=256x256' ($lines[9] -ceq 'size=256x256')
$expectedKey = [DqixThumbnailKey]::Sha256Hex($master.Fingerprint)
Assert 'Key is lowercase SHA-256 of Fingerprint' ($master.Key -ceq $expectedKey -and $master.Key -cmatch '^[0-9a-f]{64}$')
Assert 'MasterKey equals Key at 256x256' ($master.MasterKey -ceq $master.Key)
$again = [DqixThumbnailIdentity]::Master($ctx, (New-Object DqixThumbnailPoseChoice), $render)
Assert 'Master identity is deterministic for equal inputs' ($again.Key -ceq $master.Key)

# --- Key sensitivity ---
Assert 'Context id changes the key' (([DqixThumbnailIdentity]::Master((New-Context 'ctx-b' 'source-a' 'native-a' 'inventory-a'), $pose, $render)).Key -cne $master.Key)
Assert 'Source hash changes the key' (([DqixThumbnailIdentity]::Master((New-Context 'ctx-a' 'source-b' 'native-a' 'inventory-a'), $pose, $render)).Key -cne $master.Key)
Assert 'Native hash changes the key' (([DqixThumbnailIdentity]::Master((New-Context 'ctx-a' 'source-a' 'native-b' 'inventory-a'), $pose, $render)).Key -cne $master.Key)
Assert 'Inventory hash changes the key' (([DqixThumbnailIdentity]::Master((New-Context 'ctx-a' 'source-a' 'native-a' 'inventory-b'), $pose, $render)).Key -cne $master.Key)
$pose2 = New-Object DqixThumbnailPoseChoice
$pose2.AllowRestFallback = $false
Assert 'Pose choice changes the key' (([DqixThumbnailIdentity]::Master($ctx, $pose2, $render)).Key -cne $master.Key)
$render2 = [DqixThumbnailRenderOptions]::CanonicalMaster()
$render2.Yaw = 0.75
Assert 'Render options change the key' (([DqixThumbnailIdentity]::Master($ctx, $pose, $render2)).Key -cne $master.Key)
$render3 = [DqixThumbnailRenderOptions]::CanonicalMaster()
$render3.Sampling = [DqixModelSampling]::Bilinear
Assert 'Sampling changes the key' (([DqixThumbnailIdentity]::Master($ctx, $pose, $render3)).Key -cne $master.Key)
$manual = [DqixThumbnailIdentity]::Master($ctx, $pose, $render)
$manual.GeometryVersion = 'fixture-geometry-9'
Assert 'Geometry version changes the key' ($manual.Key -cne $master.Key)
$upper = New-Context 'ctx-a' 'source-a' 'native-a' 'inventory-a'
$upper.SourceSHA256 = $upper.SourceSHA256.ToUpperInvariant()
Assert 'Uppercase context hashes normalise to the same key' (([DqixThumbnailIdentity]::Master($upper, $pose, $render)).Key -ceq $master.Key)

# --- Master stability across display sizes ---
$display = [DqixThumbnailIdentity]::Display($ctx, $pose, $render, 44, 44)
Assert 'Display identity has its own size key' ($display.Key -cne $master.Key -and $display.Fingerprint.EndsWith("`nsize=44x44"))
Assert 'Display identity keeps the same MasterKey' ($display.MasterKey -ceq $master.MasterKey)
$small = $display.WithSize(0, 9999)
Assert 'WithSize clamps to 1..256' ($small.Width -eq 1 -and $small.Height -eq 256 -and $small.Fingerprint.EndsWith("`nsize=1x256"))
Assert 'WithSize does not change MasterKey' ($small.MasterKey -ceq $master.MasterKey)
Assert 'ToMaster returns the canonical 256x256 key' ($display.ToMaster().Key -ceq $master.Key -and $display.ToMaster().IsMaster)
Assert 'Master identity copies pose and render options' ($pose.ClipPolicy -ne $null -and ![Object]::ReferenceEquals($master.Pose, $pose) -and ![Object]::ReferenceEquals($master.RenderOptions, $render))
$monsterContext = New-Context 'monster-z000a' 'source-monster' 'native-monster' 'inventory-monster'
$monsterContext.Source = 'data\pack_lv5\enemy.gp2 > z000a.mon > z000a.cchr > decoded.cchr > z000a.nsbmd'
$monsterIdentity = [DqixThumbnailIdentity]::Master($monsterContext, [DqixThumbnailPoseChoice]::new(), [DqixThumbnailRenderOptions]::CanonicalMaster())
Assert 'Verified nested enemy model contexts receive Stand/Idle first-frame master policy' ($monsterIdentity.Pose.ClipPolicy -ceq 'stand-else-idle' -and $monsterIdentity.Pose.FramePolicy -ceq 'first-frame')
$pose.ClipPolicy = 'rest'
$render.Yaw = 0.99
Assert 'Mutating caller options after build does not change the identity' ([DqixThumbnailIdentity]::Master($ctx, $pose, $render).Key -cne $master.Key -and $master.Pose.ClipPolicy -ceq 'stand-else-first' -and $master.Pose.FramePolicy -ceq '0-50-80-real-alpha' -and $master.RenderOptions.Yaw -eq 0.5)
Assert 'DisplayKey is lowercased master key plus clamped size' ([DqixThumbnailKey]::DisplayKey($master.MasterKey.ToUpperInvariant(), 0, 9999) -ceq ($master.MasterKey + ':1x256'))
Assert 'DisplayKey keeps valid display size' ([DqixThumbnailKey]::DisplayKey($master.MasterKey, 44, 44) -ceq ($master.MasterKey + ':44x44'))

# --- Canonical pose / render text and resolved pose ---
$choice = New-Object DqixThumbnailPoseChoice
$choice.ClipName = 'stand'; $choice.ClipIndex = 2; $choice.FramePolicy = '0-50-80-real-alpha'; $choice.FrameFraction = 0.5
$choice.AllowOtherClipFallback = $false; $choice.AllowIgnoreAlphaFallback = $false; $choice.AllowRestFallback = $false; $choice.AllowTurnedYawFallback = $false
$text = $choice.CanonicalText()
Assert 'Pose choice canonical text is ordered and complete' ($text -ceq 'clippolicy=stand-else-first;clipname=stand;clipindex=2;framepolicy=0-50-80-real-alpha;framefraction=0.5;allowotherclipfallback=false;allowignorealphafallback=false;allowrestfallback=false;allowturnedyawfallback=false')
$resolved = New-Object DqixThumbnailResolvedPose
$resolved.PoseKind = 'clip'; $resolved.ClipRule = 'exact-stand'; $resolved.ClipIndex = 1; $resolved.ClipName = 'stand'
$resolved.FrameFraction = 0.5; $resolved.FrameAttempt = 1
$resolvedText = $resolved.CanonicalText()
Assert 'Resolved pose text carries kind, rule, index, name, fraction and attempt' ($resolvedText -ceq 'posekind=clip;cliprule=exact-stand;clipindex=1;clipname=stand;framefraction=0.5;frameattempt=1;usedotherclipfallback=false;usedignorealphafallback=false;usedrestfallback=false;usedturnedyawfallback=false')
$canonicalRender = [DqixThumbnailRenderOptions]::CanonicalMaster()
Assert 'Canonical master render defaults' ($canonicalRender.RecipeVersion -ceq 'dqix-model-raster-12' -and $canonicalRender.Yaw -eq 0.5 -and $canonicalRender.Pitch -eq 0.15 -and $canonicalRender.FieldOfView -eq 45 -and $canonicalRender.BackgroundR -eq 28 -and $canonicalRender.BackgroundG -eq 32 -and $canonicalRender.BackgroundB -eq 42 -and $canonicalRender.DrawTextured -and -not $canonicalRender.Lighting)

# --- Generator contract surface ---
Assert 'Generator implements IDqixThumbnailGenerator' ([IDqixThumbnailGenerator].IsAssignableFrom([DqixThumbnailGenerator]))
Assert 'Generator native version is dqix-native-thumb-1' ([DqixThumbnailGenerator]::NativeThumbnailVersion -ceq 'dqix-native-thumb-1')
$reasons = [Enum]::GetNames([DqixThumbnailFallbackReason])
foreach ($name in @('None','NativeDisabled','NativeUnsupportedFormat','NativeParseFailed','NativeVerificationFailed','NativeNoVisibleGeometry','NativeRenderFailed','ConverterUnavailable','ConverterFailed','EmptyGeometry','InvalidAsset')) {
    Assert ("Fallback reason $name exists") ($reasons -contains $name)
}
$result = New-Object DqixThumbnailGenerateResult
Assert 'Generate result defaults are unsuccessful with no fallback reason' (-not $result.Success -and -not $result.Visible -and $result.Generator -eq [DqixThumbnailGeneratorKind]::None -and $result.FallbackReason -eq [DqixThumbnailFallbackReason]::None -and $null -ne $result.ResolvedPose)

# GenerateMaster invalid-request refusal through an uninitialised generator (only the validation
# paths run: no resource or converter call is made).
$uninit = [System.Runtime.Serialization.FormatterServices]::GetUninitializedObject([DqixThumbnailGenerator])
$token = [Threading.CancellationToken]::None
$nullResult = $uninit.GenerateMaster($null, $token)
Assert 'Null request is refused as InvalidAsset' (-not $nullResult.Success -and $nullResult.FailureReason -eq 'InvalidAsset' -and $nullResult.Image -eq $null)
$req = New-Object DqixThumbnailRequest
$req.Context = $ctx; $req.Identity = $master
$uninit.DisableNative = $true
$badCtx = New-Context 'ctx-z' 'source-a' 'native-a' 'inventory-a'
$badCtx.IndexError = 'fixture index failure'
$req2 = New-Object DqixThumbnailRequest
$req2.Context = $badCtx; $req2.Identity = [DqixThumbnailIdentity]::Master($badCtx, $pose2, $render2)
$badResult = $uninit.GenerateMaster($req2, $token)
Assert 'Indexed-error context is refused as InvalidAsset' (-not $badResult.Success -and $badResult.FailureReason -eq 'InvalidAsset')
$req3 = New-Object DqixThumbnailRequest
$req3.Context = $ctx; $req3.Identity = $master
$mismatchCtx = New-Context 'ctx-other' 'source-a' 'native-a' 'inventory-a'
$req4 = New-Object DqixThumbnailRequest
$req4.Context = $mismatchCtx; $req4.Identity = $master
$mismatchResult = $uninit.GenerateMaster($req4, $token)
Assert 'Mismatched identity/context is refused as InvalidAsset' (-not $mismatchResult.Success -and $mismatchResult.FailureReason -eq 'InvalidAsset' -and $mismatchResult.FallbackReason -eq [DqixThumbnailFallbackReason]::None)
$emptyCtx = New-Object DqixModelContext
$emptyCtx.Id = ''
$emptyReq = New-Object DqixThumbnailRequest
$emptyReq.Context = $emptyCtx; $emptyReq.Identity = $master
$emptyResult = $uninit.GenerateMaster($emptyReq, $token)
Assert 'Empty context identity is refused as InvalidAsset' (-not $emptyResult.Success -and $emptyResult.FailureReason -eq 'InvalidAsset')

Write-Host ("PASS: {0} native thumbnail generator checks" -f $checks)
