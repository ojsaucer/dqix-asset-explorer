[CmdletBinding()]
param(
    [string]$EvidenceRoot,
    [string]$Workspace
)
# [CmdletBinding()] leaves $PSScriptRoot empty in param() defaults under -File.
if(!$EvidenceRoot){$EvidenceRoot=(Join-Path (Split-Path -Parent $PSScriptRoot) 'TEXTURE_LIBRARY_V2.work\viewer-sprite-evidence')}
if([string]::IsNullOrWhiteSpace($Workspace)){
    if(-not [string]::IsNullOrWhiteSpace($env:DQIX_WORKSPACE)){$Workspace=$env:DQIX_WORKSPACE}else{$Workspace=(Split-Path -Parent $PSScriptRoot)}
}
if(!(Test-Path -LiteralPath $Workspace -PathType Container)){throw "Prepared workspace not found: $Workspace"}
$Workspace=(Resolve-Path -LiteralPath $Workspace).Path
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$run = Join-Path $EvidenceRoot ('run_' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $run
. "$PSScriptRoot\DqixHostCompile.ps1"
Add-DqixHostCoreTypes -Root (Split-Path -Parent $PSScriptRoot) -Paths @((Join-Path $PSScriptRoot '..\src\DqixDesktop\Graphics\DqixGraphics.cs'),(Join-Path $PSScriptRoot '..\src\DqixDesktop\Containers\DqixNarc.cs'),(Join-Path $PSScriptRoot '..\src\DqixDesktop\DqixTextureCatalog.cs'),(Join-Path $PSScriptRoot '..\src\DqixDesktop\Graphics\DqixSpritePreview.cs'))
. "$PSScriptRoot\DqixGraphicsAdmission.ps1"
$checks = [Collections.Generic.List[object]]::new()
function Assert([bool]$Condition, [string]$Name) {
    if (!$Condition) { throw "Sprite preview regression: $Name" }
    $checks.Add([pscustomobject]@{ Test = $Name; Passed = $true })
}
function Reject([scriptblock]$Action, [string]$Name) {
    $failed = $false
    try { $null = & $Action } catch { $failed = $true }
    Assert $failed $Name
}
function Hash([byte[]]$Bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash($Bytes)).Replace('-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}
function Fixture([int]$Version, [int]$Selector = 0, [bool]$Tail = $false,
    [uint32[]]$Next = @(1,2,0), [uint32[]]$Ticks = @(8,60,4),
    [uint32[]]$Frames = @(0,1,0)) {
    $stream = [IO.MemoryStream]::new()
    $writer = [IO.BinaryWriter]::new($stream)
    try {
        $writer.Write([uint16]2); $writer.Write([uint16]$Version)
        for ($f = 0; $f -lt 2; $f++) {
            $writer.Write([uint16]10); $writer.Write([uint16]10)
            $writer.Write([uint16]3); $writer.Write([uint16]0)
            for ($p = 0; $p -lt 3; $p++) {
                # Base clipped at the top/left; green overlay at 1,1; blue clipped bottom/right.
                $x = @(-1,1,8)[$p]; $y = @(-1,1,8)[$p]
                $writer.Write([int16]$x); $writer.Write([int16]$y)
                $wx = 0; if ($p -eq 0) { $wx = $Selector }
                $writer.Write([uint16]$wx); $writer.Write([uint16]0)
                $indices = [byte[]]::new((8 -shl $wx) * 8)
                for ($k = 0; $k -lt $indices.Length; $k++) { $indices[$k] = $p + 1 }
                if ($p -eq 1) { $indices[0] = 0; $indices[1] = 15 }
                if ($Version -eq 3) {
                    $packed = [byte[]]::new($indices.Length / 2)
                    for ($k = 0; $k -lt $packed.Length; $k++) {
                        $packed[$k] = $indices[$k * 2] -bor ($indices[$k * 2 + 1] -shl 4)
                    }
                    $writer.Write($packed)
                } else { $writer.Write($indices) }
            }
        }
        $writer.Write([uint32]4)
        foreach ($color in @(0,0x001f,0x03e0,0x7c00)) { $writer.Write([uint16]$color) }
        if ($Tail) {
            $writer.Write([byte[]]::new(30)); $writer.Write([uint32]1)
            $name = [byte[]]::new(30)
            [Text.Encoding]::ASCII.GetBytes('source_clip').CopyTo($name, 0)
            $writer.Write($name); $writer.Write([uint32]$Next.Length)
            foreach ($v in $Next) { $writer.Write([uint32]$v) }
            foreach ($v in $Ticks) { $writer.Write([uint32]$v) }
            foreach ($v in $Frames) { $writer.Write([uint32]$v) }
        }
        return ,$stream.ToArray()
    } finally { $writer.Dispose(); $stream.Dispose() }
}

foreach ($version in @(3,4)) {
    $bytes = Fixture $version
    $document = [DqixSpritePreview]::Load($bytes, (Hash $bytes), $false)
    Assert ($document.Sprite.Frames.Count -eq 2 -and $document.Clips.Count -eq 0) "v$version source frames without filename animation"
    $bitmap = $document.RenderFrame(0)
    try {
        Assert ($bitmap.Width -eq 10 -and $bitmap.Height -eq 10) "v$version native frame dimensions"
        Assert ($bitmap.GetPixel(0,0).ToArgb() -eq [Drawing.Color]::Red.ToArgb()) "v$version negative-part clipping and red base"
        Assert ($bitmap.GetPixel(1,1).ToArgb() -eq [Drawing.Color]::Red.ToArgb()) "v$version transparent overlay preserves base"
        Assert ($bitmap.GetPixel(2,1).ToArgb() -eq [Drawing.Color]::Red.ToArgb()) "v$version out-of-palette overlay preserves base"
        Assert ($bitmap.GetPixel(3,1).ToArgb() -eq [Drawing.Color]::Lime.ToArgb()) "v$version multipart placement and order"
        Assert ($bitmap.GetPixel(9,9).ToArgb() -eq [Drawing.Color]::Blue.ToArgb()) "v$version bottom-right clipping"
        Assert ($bitmap.GetPixel(9,0).A -eq 0) "v$version transparent canvas"
        $png = Join-Path $run "synthetic-v$version-frame0.png"
        $bitmap.Save($png, [Drawing.Imaging.ImageFormat]::Png)
        $pixels = [DqixTextureCatalog]::Read($png)
        Assert ($pixels.Width -eq 10 -and $pixels.Height -eq 10 -and $pixels.Rgba[39] -eq 0) "v$version catalog native RGBA evidence"
    } finally { $bitmap.Dispose() }
    Reject { $document.RenderFrame(-1) } "v$version negative frame rejected"
    Reject { $document.RenderFrame(2) } "v$version excessive frame rejected"
}
$bytes = Fixture 3
Reject { [DqixSpritePreview]::Load($bytes, ('0' * 64), $true) } 'Hash mismatch rejected even with layout approval'
Reject { [DqixSpritePreview]::Load($bytes, ('z' * 64), $false) } 'Nonhex identity rejected'
Reject { [DqixSpritePreview]::Load($bytes, '', $false) } 'Missing identity rejected'
$hash = Hash $bytes
$document = [DqixSpritePreview]::Load($bytes, $hash.ToUpperInvariant(), $false)
$bytes[20] = 0
Assert ($document.RenderStatus -match 'Static source-frame' -and !$document.TransformSupported) 'Static-only transform status explicit'
Reject { [DqixSpritePreview]::Load($bytes, $hash, $false) } 'Changed source rejected'
$wide = Fixture 4 5
Reject { [DqixSpritePreview]::Load($wide, (Hash $wide), $false) } 'Unapproved selector-five version-four rejected'
$document = [DqixSpritePreview]::Load($wide, (Hash $wide), $true)
Assert ($document.Sprite.Frames[0].Parts[0].Width -eq 256) 'Explicit source-bound wide-v4 approval accepted'
$narrow = Fixture 4 4
$null = [DqixSpritePreview]::Load($narrow, (Hash $narrow), $false)
Assert $true 'Selector-four remains admitted without approval'

$animated = Fixture 3 0 $true
$doc = [DqixSpritePreview]::Load($animated, (Hash $animated), $false)
$clip = $doc.Clips[0]
Assert ($doc.AnimationTailValid -and $clip.Name -eq 'source_clip') 'Fixed-slot named animation parsed'
Assert (($clip.FrameIndices -join ',') -eq '0,1,0' -and ($clip.NextStepIndices -join ',') -eq '1,2,0') 'Source sequence arrays preserved'
Assert ($clip.SequenceVerified -and $clip.LoopVerified -and $clip.Loop) 'Runtime-backed next links and whole-clip cycle'
Assert (!$clip.PlaybackVerified -and $clip.DurationsMilliseconds.Length -eq 0 -and ($clip.DurationTicks -join ',') -eq '8,60,4') 'Unverified milliseconds never synthesized'
Assert (!$clip.TransformSupported -and $clip.UnsupportedReason -match 'strict elapsed') 'Timing and transform blockers explicit'
$nonlinear = Fixture 3 0 $true @(2,0,1)
$clip = [DqixSpritePreview]::Load($nonlinear, (Hash $nonlinear), $false).Clips[0]
Assert (($clip.SequenceStepIndices -join ',') -eq '0,2,1') 'Next links followed instead of filename or record order'
$hold = Fixture 3 0 $true @(1,2,2)
$clip = [DqixSpritePreview]::Load($hold, (Hash $hold), $false).Clips[0]
Assert ($clip.TerminalHold -and $clip.LoopVerified -and !$clip.Loop) 'Last-step self-link is terminal hold, not whole-clip loop'
$badLink = Fixture 3 0 $true @(1,2,99)
$clip = [DqixSpritePreview]::Load($badLink, (Hash $badLink), $false).Clips[0]
Assert (!$clip.SequenceVerified -and !$clip.LoopVerified -and !$clip.PlaybackVerified) 'Bad next link exposes unsupported clip without inventing sequence'
$badFrame = Fixture 3 0 $true @(1,2,0) @(8,60,4) @(0,99,0)
$doc = [DqixSpritePreview]::Load($badFrame, (Hash $badFrame), $false)
Assert (!$doc.AnimationTailValid -and $doc.Clips.Count -eq 0 -and $doc.AnimationStatus -match 'frame index') 'Malformed frame-index tail disabled, static frames retained'
$truncated = [byte[]]$animated[0..($animated.Length - 2)]
$doc = [DqixSpritePreview]::Load($truncated, (Hash $truncated), $false)
Assert (!$doc.AnimationTailValid -and $doc.Sprite.Frames.Count -eq 2) 'Truncated animation disabled without losing frame stepping'
$junk = [byte[]]($animated + [byte]1)
$doc = [DqixSpritePreview]::Load($junk, (Hash $junk), $false)
Assert (!$doc.AnimationTailValid -and $doc.AnimationStatus -match 'Unexplained') 'Trailing unexplained bytes disabled'
$empty = Fixture 3 0 $true @() @() @()
$clip = [DqixSpritePreview]::Load($empty, (Hash $empty), $false).Clips[0]
Assert (!$clip.SequenceVerified -and !$clip.PlaybackVerified) 'Empty clip unsupported'
$partialCycle = Fixture 3 0 $true @(1,2,1)
$clip = [DqixSpritePreview]::Load($partialCycle, (Hash $partialCycle), $false).Clips[0]
Assert ($clip.SequenceVerified -and !$clip.LoopVerified -and !$clip.Loop) 'Partial cycle does not claim whole-clip loop capability'
$brokenName = [byte[]]$animated.Clone()
$tailOffset = $animated.Length - 104
for ($k = 0; $k -lt 30; $k++) { $brokenName[$tailOffset + 34 + $k] = 65 }
$doc = [DqixSpritePreview]::Load($brokenName, (Hash $brokenName), $false)
Assert (!$doc.AnimationTailValid -and $doc.AnimationStatus -match 'Unterminated') 'Unterminated animation name disabled'
$brokenCount = [byte[]]$animated.Clone()
[BitConverter]::GetBytes([uint32]::MaxValue).CopyTo($brokenCount, $tailOffset + 64)
$doc = [DqixSpritePreview]::Load($brokenCount, (Hash $brokenCount), $false)
Assert (!$doc.AnimationTailValid -and $doc.AnimationStatus -match 'Truncated animation step') 'Excessive animation count bounded'

$research = Join-Path $Workspace 'TEXTURE_LIBRARY_V2.work\context-refinement-20261012\research'
$decomp = Join-Path $research 'dqix-decomp-cfa6f3853d38bec8283798dde99c1dc13ead5c13'
$researchSpec = Join-Path $research 'Sprites.md'
if (!(Test-Path -LiteralPath $researchSpec -PathType Leaf)) {
    # Sprites.md is only hashed as a reference here; the test does not parse it. The committed
    # docs/specs/spr.md carries the same layout record inside the repository.
    $researchSpec = Join-Path $PSScriptRoot '..\docs\specs\spr.md'
}
$referencePaths = @(
    $researchSpec,
    (Join-Path $decomp 'src\Combat\Main\AdvanceStreamRecord0204724c.cpp'),
    (Join-Path $decomp 'src\Combat\Main\RecomputeField0x7c.cpp'),
    (Join-Path $decomp 'src\Combat\Main\UpdateTableEntryValue0204792c.cpp'),
    (Join-Path $decomp 'src\Combat\Main\SubmitTransformedGxCommands_02047448.cpp'),
    (Join-Path $decomp 'src\Combat\Overlay_17\0218b688.cpp'),
    (Join-Path $PSScriptRoot '..\data\dqix-sprite-layout-evidence.json')
)
$presentReferencePaths = @($referencePaths | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf })
$missingReferencePaths = @($referencePaths | Where-Object { !(Test-Path -LiteralPath $_ -PathType Leaf) })
$presentReferencePaths | ForEach-Object {
    [pscustomobject]@{ Path = $_; SHA256 = (Get-FileHash -LiteralPath $_ -Algorithm SHA256).Hash }
} | Export-Csv -LiteralPath "$run\reference-hashes.csv" -NoTypeInformation
foreach ($missingReference in $missingReferencePaths) {
    Write-Host "NOT RUN: reference hash unavailable (prepared research input not in repo or workspace): $missingReference"
}
$evidencePath = Join-Path $PSScriptRoot '..\data\dqix-sprite-layout-evidence.json'
$layoutEvidence = Get-Content -LiteralPath $evidencePath -Raw | ConvertFrom-Json
$requiredReal = [Collections.Generic.List[string]]::new()
$requiredReal.Add((Join-Path $Workspace 'TEXTURE_LIBRARY_V2.work\context-refinement-20261012\evidence\source-context-evidence.csv'))
$requiredReal.Add((Join-Path $Workspace 'TEXTURE_LIBRARY_V2.work\context-refinement-20261012\manifests\occurrences.csv'))
foreach ($relative in @('UNPACKED\data\data\ani\n001a_test.spr','UNPACKED\data\data\menu\dqa_rox.spr',
    'UNPACKED\data\data\ani\n303.spr','UNPACKED\data\data\ani\taru_02.spr')) {
    $requiredReal.Add((Join-Path $Workspace $relative))
}
foreach ($resource in $layoutEvidence.RuntimeResources) { $requiredReal.Add((Join-Path $Workspace $resource.RelativePath)) }
$missingReal = @($requiredReal | Where-Object { !(Test-Path -LiteralPath $_ -PathType Leaf) } | Select-Object -Unique)
$unbound = @()
$corpus = [Collections.Generic.List[object]]::new()
$clipRows = [Collections.Generic.List[object]]::new()
$nativeFrames = [Collections.Generic.List[object]]::new()
$skipped = $false
$skipReason = ''
if ($missingReal.Count -gt 0) {
    $skipped = $true
    $relativeMissing = @($missingReal | ForEach-Object {
        if ($_.StartsWith($Workspace, [StringComparison]::OrdinalIgnoreCase)) { $_.Substring($Workspace.Length).TrimStart('\') } else { $_ }
    })
    $skipReason = 'Prepared workspace inputs are missing under ' + $Workspace + ': ' + ($relativeMissing -join '; ') + '. The real-source corpus and native-frame assertions were not run. Pass -Workspace or set DQIX_WORKSPACE to a prepared workspace; no ROM or workspace file is changed by this test.'
    Write-Host ('SKIPPED: Test-DqixSpritePreview.ps1 real-source checks not run: ' + $skipReason)
} else {
    $approvals = Read-DqixSpriteLayoutEvidence $evidencePath $Workspace $true
$sourceRows = Import-Csv (Join-Path $Workspace 'TEXTURE_LIBRARY_V2.work\context-refinement-20261012\evidence\source-context-evidence.csv')
$unbound = @($sourceRows | Where-Object { $_.SourcePath -match '\.spr$' -and $_.SourceSHA256 -notmatch '^[a-fA-F0-9]{64}$' })
$unbound | Select-Object Source,SourcePath,Reason | Export-Csv "$run\unbound-source-evidence.csv" -NoTypeInformation
$sources = @($sourceRows | Where-Object { $_.SourcePath -match '\.spr$' -and $_.SourceSHA256 -match '^[a-fA-F0-9]{64}$' } |
    Sort-Object SourcePath -Unique)
# One streaming occurrence binds the test to the current refined metadata without rewriting it.
$occurrence = Import-Csv (Join-Path $Workspace 'TEXTURE_LIBRARY_V2.work\context-refinement-20261012\manifests\occurrences.csv') |
    Where-Object { $_.Kind -eq 'sprite-part' } | Select-Object -First 1
Assert ($null -ne $occurrence -and $occurrence.SourceSHA256 -match '^[a-fA-F0-9]{64}$') 'Current refined sprite occurrence identity present'
$prepared = [DqixTextureCatalog]::Prepare([Management.Automation.PSObject[]]@($occurrence))
Assert ($prepared[0].SourcePath -eq $occurrence.SourcePath) 'Reuse catalog occurrence provenance'
$occurrence | Select-Object Source,SourcePath,SourceSHA256,Kind,Layout,ContextRefinementRule |
    Export-Csv "$run\refined-occurrence.csv" -NoTypeInformation
foreach ($row in $sources) {
    $bytes = [IO.File]::ReadAllBytes($row.SourcePath)
    $approval = Get-DqixSpriteLayoutApproval $approvals $row.Source $row.SourcePath
    $doc = [DqixSpritePreview]::Load($bytes, $row.SourceSHA256, ($null -ne $approval))
    $corpus.Add([pscustomobject]@{
        Source = $row.Source; SourceSHA256 = $doc.SourceSHA256; Frames = $doc.Sprite.Frames.Count
        Bits = $doc.Sprite.Bits; Clips = $doc.Clips.Count; TailValid = $doc.AnimationTailValid
        AnimationStatus = $doc.AnimationStatus
    })
    foreach ($clip in $doc.Clips) {
        $clipRows.Add([pscustomobject]@{
            Source = $row.Source; SourceSHA256 = $doc.SourceSHA256; Name = $clip.Name
            FrameIndices = $clip.FrameIndices -join ','; NextStepIndices = $clip.NextStepIndices -join ','
            DurationTicks = $clip.DurationTicks -join ','; SequenceStepIndices = $clip.SequenceStepIndices -join ','
            SequenceVerified = $clip.SequenceVerified; PlaybackVerified = $clip.PlaybackVerified
            LoopVerified = $clip.LoopVerified; Loop = $clip.Loop; TerminalHold = $clip.TerminalHold
            TransformSupported = $clip.TransformSupported; Evidence = $clip.Evidence
            UnsupportedReason = $clip.UnsupportedReason
        })
    }
}
Assert ($corpus.Count -gt 0 -and $clipRows.Count -gt 0) 'Real source-bound corpus and named clips reproduced'
Assert (@($clipRows | Where-Object PlaybackVerified).Count -eq 0) 'Corpus does not claim unproved timed playback'
foreach ($relative in @('UNPACKED\data\data\ani\n001a_test.spr','UNPACKED\data\data\menu\dqa_rox.spr',
    'UNPACKED\data\data\ani\n303.spr','UNPACKED\data\data\ani\taru_02.spr')) {
    $path = Join-Path $Workspace $relative
    $bytes = [IO.File]::ReadAllBytes($path)
    $doc = [DqixSpritePreview]::Load($bytes, (Hash $bytes), $false)
    Assert $doc.AnimationTailValid "$relative animation format reproduced"
    if ($relative -match 'n303') {
        Assert (@($doc.Clips | Where-Object { $_.Name -like 'talk_*' -and $_.TerminalHold -and !$_.Loop }).Count -eq 8) 'Real n303 talk clips prove terminal self-links'
    }
    $bitmap = $doc.RenderFrame(0)
    try {
        $png = Join-Path $run (([IO.Path]::GetFileNameWithoutExtension($path)) + '-native-frame0.png')
        $bitmap.Save($png, [Drawing.Imaging.ImageFormat]::Png)
        $pixels = [DqixTextureCatalog]::Read($png)
        Assert ($pixels.Width -eq $doc.Sprite.Frames[0].Width -and $pixels.Height -eq $doc.Sprite.Frames[0].Height) "$relative raw frame dimensions, no enlargement"
        $nativeFrames.Add([pscustomobject]@{
            SourceRelativePath = $relative; SourceSHA256 = $doc.SourceSHA256; FrameIndex = 0
            Width = $pixels.Width; Height = $pixels.Height; PixelHash = $pixels.Hash
            PreviewPath = $png; RenderStatus = $doc.RenderStatus
        })
    } finally { $bitmap.Dispose() }
}
}
$corpus | Export-Csv "$run\source-audit.csv" -NoTypeInformation
$clipRows | Export-Csv "$run\clip-audit.csv" -NoTypeInformation
$nativeFrames | Export-Csv "$run\native-frame-audit.csv" -NoTypeInformation
$checks | Export-Csv "$run\checks.csv" -NoTypeInformation
@'
Integration: compile DqixSpritePreview.cs with DqixGraphics.cs (System.Drawing). Catalog is reused for provenance and native RGBA evidence in the test harness. Load accepts exact source bytes, expected SHA256, and only a caller's exact-source wide-v4 approval. Do not infer approval from an asset filename or another source's hash.
RenderFrame returns a caller-owned disposable Bitmap. It composes original parts at native frame dimensions; it does not emulate world transforms or hardware geometry. No canonical images, sheets, classifier, viewer or manifests are changed.
Clips.FrameIndices is SOURCE RECORD ORDER. SequenceStepIndices follows NextStepIndices from source step 0. Use those indices to inspect a linked sequence, never invent filename-sequence animation. DurationTicks preserves raw unsigned values; DurationsMilliseconds is empty and PlaybackVerified=false because no wall-clock conversion was proved.
Loop/LoopVerified describe only a reachable whole-clip cycle or terminal self-hold in the source next-step graph, not external object lifetime. TerminalHold=true and Loop=false distinguish the n303 talk endings. Partial cycles remain unclassified. Empty/out-of-range-next clips cannot claim sequence/playback verification.
Malformed animation tails are quarantined (AnimationTailValid=false, no Clips, explicit AnimationStatus) while valid source frames remain available. Static/source structural errors or identity/layout violations throw.
Pinned USA loader disassembly 02047D50-02047E68 proves 30-byte tail prefix, count/name slots and three arrays interleaved into next/duration/frame rows. Original runtime function fingerprints are recorded in dqix-sprite-layout-evidence.json (itself hashed here). AdvanceStreamRecord0204724c performs a strict elapsed > duration comparison, follows next and resets the tick origin; data_02114e00 pauses advancement. RecomputeField0x7c selects step 0; UpdateTableEntryValue0204792c can randomize the tick phase. Overlay_17/0218b688.cpp increments the shared tick once per main-loop iteration with speed/pause-dependent sync. Sprites.md calls 60ths-of-second timing INFERRED. Therefore neither multiplying duration by 1000/60 nor treating duration as exact frame dwell is supported. No timed playback is enabled.
Transform support is false: SubmitTransformedGxCommands_02047448 applies external translation/rotation/scale/anchoring unavailable in this source-only API. Static composition must not be described as game-accurate rendering.
source-audit.csv is restricted to hash-bound source-context evidence; unbound-source-evidence.csv lists excluded context rows rather than manufacturing metadata identities. refined-occurrence.csv records one current metadata occurrence. Native frame audit hashes explicitly distinguish original source bytes from preview pixels.
'@ | Set-Content "$run\integration-evidence.txt" -Encoding UTF8
$summary = [ordered]@{
    Checks = $checks.Count; Sources = $corpus.Count; Clips = $clipRows.Count
    SourceEvidenceRowsWithoutHashSkipped = $unbound.Count
    MalformedTails = @($corpus | Where-Object { !$_.TailValid }).Count
    VerifiedPlaybackClips = 0; MillisecondsConversionVerified = $false
    ExternalTransformsSupported = $false; EvidenceDirectory = $run
    TimingBlocker = 'Pinned runtime uses strict elapsed-global-iteration > stored duration; 60 Hz conversion remains inferred. No timer playback enabled.'
    Skipped = $skipped; RealDataChecksRun = (-not $skipped)
}
if ($skipped) { $summary.SkipReason = $skipReason }
$summary | ConvertTo-Json | Set-Content "$run\summary.json" -Encoding UTF8
Get-Content "$run\summary.json"
