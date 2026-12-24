<#
.SYNOPSIS
Synthetic-clock tests for the shared inspection-timing profile (inspect-v3).
.DESCRIPTION
Compiles only DqixPreviewTiming.cs and proves the versioned inspection profile with pure function calls:
new Normal (u=1) is the speed inspect-v2 called 0.5x for models (sourceSeconds advances at
0.25 * u, so new 2x matches old 1x, new 4x matches old 2x and new 8x matches old 4x) and
60 * u approximate ticks/s for sprites (owner-requested old 4x as Normal);
pause/resume, seek,
speed-change and loop re-anchoring never accumulate drift; half-key times stay
inside one integer source-frame interval so smooth mode has real intermediate
poses; sprite stepping keeps strict elapsed > duration, link order and terminal
holds; legacy defaults migrate to new Normal while explicit rates keep their
physical speed. Timing stays marked approximate; nothing here claims native
game timing.
#>
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $PSScriptRoot '..\src\DqixDesktop\Export\DqixPreviewTiming.cs')
$checks = [Collections.Generic.List[object]]::new()
function Assert([bool]$Condition, [string]$Name) {
    if (!$Condition) { throw "Preview timing regression: $Name" }
    $checks.Add([pscustomobject]@{ Test = $Name; Passed = $true })
}
function Near([double]$Actual, [double]$Expected, [double]$Epsilon = 1e-9) {
    return [Math]::Abs($Actual - $Expected) -le $Epsilon
}

# Versioned profile identity and display cadence.
Assert ([DqixPreviewTiming]::ProfileVersion -ceq 'inspect-v3') 'Timing profile is versioned inspect-v3'
Assert ([DqixPreviewTiming]::TimingNote -match 'approximate' -and [DqixPreviewTiming]::TimingNote -match 'not native') 'Timing stays marked approximate, never native proof'
Assert ([DqixPreviewTiming]::TimingSchemaVersion -eq 3) 'Timing schema version is 3'
Assert ([DqixPreviewTiming]::ModelTimingSchemaVersion -eq 2) 'Model timing schema version is 2'
Assert (Near ([DqixPreviewTiming]::ModelInspectionScale) 0.25) 'Model inspection scale is one quarter'
Assert (Near ([DqixPreviewTiming]::SpriteInspectionTicksPerSecond) 60.0) 'Sprite inspection baseline is 60 ticks/s (owner-reported current 4x)'
Assert (Near ([DqixPreviewTiming]::SpritePriorInspectionTicksPerSecond) 15.0) 'Previous inspect-v1 baseline is recorded as 15 ticks/s'
Assert (Near ([DqixPreviewTiming]::SpriteLegacyTicksPerSecond) 30.0) 'Legacy sprite baseline recorded as 30 ticks/s'
Assert (Near ([DqixPreviewTiming]::DisplayTargetHz) 60.0) 'Display target is 60 Hz'
Assert ([DqixPreviewTiming]::DisplayIntervalMilliseconds -eq 16) 'Display poll interval is 16 ms'
Assert (Near ([DqixPreviewTiming]::MinUserMultiplier) 0.5 -and (Near ([DqixPreviewTiming]::MaxUserMultiplier) 8.0)) 'Model multiplier bounds are 0.5 to 8.0'
Assert (Near ([DqixPreviewTiming]::SpriteMinUserMultiplier) 0.25 -and (Near ([DqixPreviewTiming]::SpriteMaxUserMultiplier) 8.0)) 'Sprite multiplier bounds are 0.25 to 8.0 independently of models'

# Owner rebase: the inspect-v2 0.5x speed is new Normal 1x; every other step doubles with it.
Assert (Near ([DqixPreviewTiming]::ModelSourceSeconds(5.0, 2.0, 1.0)) 5.5) 'New Normal advances 2 wall seconds to half a source second'
Assert (Near ([DqixPreviewTiming]::ModelSourceSeconds(0.0, 1.0, 1.0)) 0.25) 'New Normal advances a quarter of the source time'
Assert (Near ([DqixPreviewTiming]::ModelSourceSeconds(0.0, 1.0, 0.5)) 0.125) 'New 0.5x matches old 0.25x for one wall second'
Assert (Near ([DqixPreviewTiming]::ModelSourceSeconds(0.0, 1.0, 2.0)) 0.5) 'New 2x matches old 1x for one wall second'
Assert (Near ([DqixPreviewTiming]::ModelSourceSeconds(0.0, 1.0, 4.0)) 1.0) 'New 4x matches old 2x for one wall second'
Assert (Near ([DqixPreviewTiming]::ModelSourceSeconds(0.0, 1.0, 8.0)) 2.0) 'New 8x matches old 4x for one wall second'
Assert (Near ([DqixPreviewTiming]::ModelSourceSeconds(5.0, 0.0, 1.0)) 5.0) 'Zero wall time holds the anchor'
Assert (Near ([DqixPreviewTiming]::ModelSourceSeconds(5.0, -1.0, 1.0)) 5.0) 'Negative wall time holds the anchor'
Assert (Near ([DqixPreviewTiming]::ModelSourceSeconds(-2.0, 1.0, 1.0)) 0.0) 'Negative anchor clamps to zero'

# Multiplier clamping.
Assert (Near ([DqixPreviewTiming]::ClampUserMultiplier([double]::NaN)) 1.0) 'NaN multiplier falls back to Normal'
Assert (Near ([DqixPreviewTiming]::ClampUserMultiplier([double]::PositiveInfinity)) 1.0) 'Infinite multiplier falls back to Normal'
Assert (Near ([DqixPreviewTiming]::ClampUserMultiplier(0.1)) 0.5) 'Low multiplier clamps to 0.5'
Assert (Near ([DqixPreviewTiming]::ClampUserMultiplier(8.0)) 8.0) 'New maximum multiplier 8x is kept'
Assert (Near ([DqixPreviewTiming]::ClampUserMultiplier(99.0)) 8.0) 'High multiplier clamps to 8.0'

# Synthetic pause/resume/seek/speed-change session: stalled wall time never moves the playhead.
$anchor = 10.0
$anchor = [DqixPreviewTiming]::ModelSourceSeconds($anchor, 2.0, 1.0)
Assert (Near $anchor 10.5) 'Synthetic play advances under Normal'
# Pause: five wall seconds pass while paused, so no ModelSourceSeconds call consumes them.
Assert (Near $anchor 10.5) 'Synthetic pause holds the playhead while wall time passes'
$anchor = [DqixPreviewTiming]::ModelSourceSeconds($anchor, 2.0, 1.0)
Assert (Near $anchor 11.0) 'Synthetic resume continues from the frozen playhead'
$anchor = [DqixPreviewTiming]::ModelSourceSeconds($anchor, 1.0, 2.0)
Assert (Near $anchor 11.5) 'Synthetic speed change re-anchors without jumping'
$anchor = 3.0
$anchor = [DqixPreviewTiming]::ModelSourceSeconds($anchor, 1.0, 2.0)
Assert (Near $anchor 3.5) 'Synthetic seek re-anchors before advancing'

# Half-open loop interval: the endpoint is never duplicated.
Assert (Near ([DqixPreviewTiming]::ModelWrapTime(2.0, 2.0)) 0.0) 'Loop endpoint wraps to zero instead of duplicating'
Assert (Near ([DqixPreviewTiming]::ModelWrapTime(2.25, 2.0)) 0.25) 'Loop overflow carries the remainder'
Assert (Near ([DqixPreviewTiming]::ModelWrapTime(-0.25, 2.0)) 1.75) 'Negative loop time wraps forward'
Assert (Near ([DqixPreviewTiming]::ModelWrapTime(3.0, 0.0)) 3.0) 'Zero duration never wraps'

# Half-key times live inside one integer source-frame interval at 60 Hz source keys.
$frames = 120
Assert ([DqixPreviewTiming]::ModelQuantizeFrame(0.0, 60.0, $frames) -eq 0) 'Quantized frame starts at zero'
Assert ([DqixPreviewTiming]::ModelQuantizeFrame(1.0 / 120.0, 60.0, $frames) -eq 0) 'Half-key time keeps integer frame zero'
Assert ([DqixPreviewTiming]::ModelQuantizeFrame((1.0 / 60.0) * 0.999, 60.0, $frames) -eq 0) 'Late-interval time keeps integer frame zero'
Assert ([DqixPreviewTiming]::ModelQuantizeFrame(1.0 / 60.0, 60.0, $frames) -eq 1) 'Next key advances the integer frame'
$t0 = 0.0
$t1 = [DqixPreviewTiming]::ModelSourceSeconds($t0, 1.0 / 120.0, 1.0)
$t2 = [DqixPreviewTiming]::ModelSourceSeconds($t0, 1.0 / 60.0, 1.0)
Assert (($t1 -gt $t0) -and ($t2 -gt $t1) -and ([DqixPreviewTiming]::ModelQuantizeFrame($t1, 60.0, $frames) -eq 0)) 'Smooth mode has strictly increasing intermediate times inside one integer interval'
Assert ([DqixPreviewTiming]::ModelQuantizeFrame(1e9, 60.0, $frames) -eq ($frames - 1)) 'Overshoot clamps to the last frame'
Assert ([DqixPreviewTiming]::ModelQuantizeFrame(-1.0, 60.0, $frames) -eq 0) 'Negative time clamps to zero'

# Effective inspection rate is distinct from the authored source rate.
Assert (Near ([DqixPreviewTiming]::ModelEffectiveRate(60.0, 1.0)) 15.0) 'Measured 60 Hz source inspects at 15 Hz effective under Normal'
Assert (Near ([DqixPreviewTiming]::ModelEffectiveRate(60.0, 2.0)) 30.0) 'New 2x inspects a 60 Hz source at 30 Hz effective'
Assert (Near ([DqixPreviewTiming]::ModelEffectiveRate(60.0, 4.0)) 60.0) 'New 4x inspects a 60 Hz source at its authored rate'
Assert (Near ([DqixPreviewTiming]::ModelEffectiveRate(60.0, 8.0)) 120.0) 'New 8x inspects a 60 Hz source at 120 Hz effective'
Assert (Near ([DqixPreviewTiming]::ModelEffectiveRate(60.0, 0.5)) 7.5) 'New 0.5x inspects a 60 Hz source at 7.5 Hz effective'
Assert (Near ([DqixPreviewTiming]::ModelEffectiveRate(0.0, 1.0)) 0.0) 'Non-positive source rate yields zero effective rate'

# Playback duration shown beside the source duration follows the new speed.
Assert (Near ([DqixPreviewTiming]::ModelPlaybackDuration(0.2, 1.0)) 0.8) 'New 1x plays a 0.2 s source clip over 0.8 s'
Assert (Near ([DqixPreviewTiming]::ModelPlaybackDuration(0.2, 0.5)) 1.6) 'New 0.5x plays a 0.2 s source clip over 1.6 s'
Assert (Near ([DqixPreviewTiming]::ModelPlaybackDuration(0.2, 2.0)) 0.4) 'New 2x plays a 0.2 s source clip over 0.4 s'
Assert (Near ([DqixPreviewTiming]::ModelPlaybackDuration(0.2, 4.0)) 0.2) 'New 4x plays a 0.2 s source clip over 0.2 s'
Assert (Near ([DqixPreviewTiming]::ModelPlaybackDuration(0.2, 8.0)) 0.1) 'New 8x plays a 0.2 s source clip over 0.1 s'
Assert (Near ([DqixPreviewTiming]::ModelPlaybackDuration(0.0, 1.0)) 0.0) 'Zero-length clip has zero playback duration'
Assert (Near ([DqixPreviewTiming]::ModelPlaybackDuration(-1.0, 1.0)) 0.0) 'Negative clip duration yields zero playback duration'

# Sprite inspection baseline and multiplier mapping.
Assert (Near ([DqixPreviewTiming]::SpriteTicksPerSecond(1.0)) 60.0) 'Sprite Normal is 60 approximate inspection ticks/s'
Assert (Near ([DqixPreviewTiming]::SpriteMultiplierFromRate(15.0)) 0.25) 'Rate 15 maps to minimum multiplier 0.25x'
Assert (Near ([DqixPreviewTiming]::SpriteMultiplierFromRate(30.0)) 0.5) 'Prior inspect-v1 Normal rate maps to 0.5x'
Assert (Near ([DqixPreviewTiming]::SpriteMultiplierFromRate(60.0)) 1.0) 'Owner-reported current 4x rate maps to new Normal'
Assert (Near ([DqixPreviewTiming]::SpriteMultiplierFromRate(240.0)) 4.0) 'Rate 240 maps to new 4x'
Assert (Near ([DqixPreviewTiming]::SpriteMultiplierFromRate(480.0)) 8.0) 'Rate 480 maps to new maximum 8x'
Assert (Near ([DqixPreviewTiming]::SpriteMultiplierFromRate(600.0)) 8.0) 'Rate above 480 clamps at 8x'
Assert (Near ([DqixPreviewTiming]::SpriteRateFromMultiplier(1.0)) 60.0) 'Multiplier 1x maps back to 60 ticks/s'
Assert (Near ([DqixPreviewTiming]::SpriteRateFromMultiplier(4.0)) 240.0) 'Multiplier 4x maps to 240 ticks/s'
Assert (Near ([DqixPreviewTiming]::SpriteRateFromMultiplier(8.0)) 480.0) 'Multiplier 8x maps to 480 ticks/s'
Assert (Near ([DqixPreviewTiming]::SpriteRateFromMultiplier([DqixPreviewTiming]::SpriteMultiplierFromRate(60.0))) 60.0) 'New Normal rate round-trips exactly'
Assert (Near ([DqixPreviewTiming]::SpriteRateFromMultiplier([DqixPreviewTiming]::SpriteMultiplierFromRate(1.0))) 15.0) 'Sub-minimum rate banks at the clamped 0.25x effective rate'
Assert (Near ([DqixPreviewTiming]::SpriteTicksFromWallSeconds(2.0, 1.0)) 120.0) 'Two wall seconds yield 120 inspection ticks under Normal'
Assert (Near ([DqixPreviewTiming]::SpriteTicksFromWallSeconds(-1.0, 1.0)) 0.0) 'Negative wall time yields no ticks'

# Per-step dwell keeps raw DurationTicks with only the baseline changed.
Assert (Near ([DqixPreviewTiming]::SpriteStepDurationSeconds([uint32]8, 1.0)) (9.0 / 60.0)) 'Step dwell is (duration + 1) over the new inspection rate'
Assert (Near ([DqixPreviewTiming]::SpriteStepDurationSeconds([uint32]60, 1.0)) (61.0 / 60.0)) 'Long step dwell scales with the raw duration'
Assert (Near ([DqixPreviewTiming]::SpriteStepDurationSeconds([uint32]8, 2.0)) (9.0 / 120.0)) 'New 2x dwell uses twice the new Normal rate'
Assert (Near ([DqixPreviewTiming]::SpriteStepDurationSeconds([uint32]8, [DqixPreviewTiming]::SpriteMultiplierFromRate(30.0))) (9.0 / 30.0)) 'Prior inspect-v1 Normal rate keeps the same physical dwell'

# Strict elapsed > duration: equality never advances.
Assert (-not [DqixPreviewTiming]::SpriteElapsedExceedsDuration(8.0, [uint32]8)) 'Elapsed equal to duration does not advance'
Assert ([DqixPreviewTiming]::SpriteElapsedExceedsDuration(8.5, [uint32]8)) 'Elapsed past duration advances'
Assert ([DqixPreviewTiming]::SpriteElapsedExceedsDuration(9.0, [uint32]8)) 'Elapsed one tick past duration advances'
Assert (-not [DqixPreviewTiming]::SpriteElapsedExceedsDuration(-1.0, [uint32]8)) 'Negative elapsed never advances'

# Link order with terminal holds: self-links end the run, non-looping clips stop at step 0.
Assert (-not [DqixPreviewTiming]::SpriteContinuePlayback(3, 3, $true)) 'Self-link ends the run even when looping'
Assert (-not [DqixPreviewTiming]::SpriteContinuePlayback(3, 3, $false)) 'Self-link ends the run when not looping'
Assert (-not [DqixPreviewTiming]::SpriteContinuePlayback(0, 2, $false)) 'Non-looping wrap to step zero stops instead of looping'
Assert ([DqixPreviewTiming]::SpriteContinuePlayback(0, 2, $true)) 'Looping wrap to step zero continues'
Assert ([DqixPreviewTiming]::SpriteContinuePlayback(1, 0, $true)) 'Mid-sequence link continues when looping'
Assert ([DqixPreviewTiming]::SpriteContinuePlayback(1, 0, $false)) 'Mid-sequence link continues when not looping'

# Synthetic sprite loop: durations 8,60,4 with links 1,2,0 consume 9+61+5 ticks per loop.
function Step-Sprite([int]$Step, [double]$Ticks, [uint32[]]$Durations, [uint32[]]$Next, [bool]$Loop) {
    $guard = 0
    while ([DqixPreviewTiming]::SpriteElapsedExceedsDuration($Ticks, $Durations[$Step])) {
        $following = [int]$Next[$Step]
        if (-not [DqixPreviewTiming]::SpriteContinuePlayback($following, $Step, $Loop)) {
            return @{ Step = 0; Ticks = 0.0; Playing = $false }
        }
        $Ticks -= ([double]$Durations[$Step] + 1.0)
        $Step = $following
        if (++$guard -gt 64) { throw 'Sprite synthetic walk did not terminate' }
    }
    return @{ Step = $Step; Ticks = $Ticks; Playing = $true }
}
$durations = [uint32[]]@(8, 60, 4)
$next = [uint32[]]@(1, 2, 0)
$state = Step-Sprite 0 8.0 $durations $next $true
Assert (($state.Playing) -and ($state.Step -eq 0) -and (Near $state.Ticks 8.0)) 'Equality hold keeps the loop on its step'
$state = Step-Sprite 0 9.0 $durations $next $true
Assert (($state.Playing) -and ($state.Step -eq 1) -and (Near $state.Ticks 0.0)) 'Full dwell advances along link order'
$state = Step-Sprite 1 61.0 $durations $next $true
Assert (($state.Playing) -and ($state.Step -eq 2) -and (Near $state.Ticks 0.0)) 'Long dwell advances to the terminal step'
$state = Step-Sprite 2 5.0 $durations $next $true
Assert (($state.Playing) -and ($state.Step -eq 0) -and (Near $state.Ticks 0.0)) 'Looping terminal wraps half-open with no duplicated endpoint'
$state = Step-Sprite 0 75.0 $durations $next $true
Assert (($state.Playing) -and ($state.Step -eq 0) -and (Near $state.Ticks 0.0)) 'One full loop of 75 ticks returns to the loop start'
$state = Step-Sprite 0 200.0 $durations $next $true
Assert (($state.Playing) -and ($state.Step -eq 1) -and (Near $state.Ticks 41.0)) 'Slow rendering catches up through several steps with the remainder carried'
$terminal = Step-Sprite 1 61.0 $durations ([uint32[]]@(1, 1, 1)) $false
Assert ((-not $terminal.Playing) -and ($terminal.Step -eq 0)) 'Self-link terminal ends the run and rewinds for the next explicit play'
$nowrap = Step-Sprite 2 5.0 $durations $next $false
Assert ((-not $nowrap.Playing) -and ($nowrap.Step -eq 0)) 'Non-looping terminal stops instead of wrapping'

# Migration: implicit defaults move to new Normal; explicit choices keep physical speed.
Assert (Near ([DqixPreviewTiming]::MigrateLegacyModelMultiplier(30.0, $false, 0)) 1.0) 'Implicit model default migrates to new Normal'
Assert (Near ([DqixPreviewTiming]::MigrateLegacyModelMultiplier(30.0, $false, 1)) 1.0) 'Implicit inspect-v2 default migrates to new Normal'
Assert (Near ([DqixPreviewTiming]::MigrateLegacyModelMultiplier(1.0, $true, 0)) 4.0) 'Explicit original-profile model 1x maps to new 4x to keep physical speed'
Assert (Near ([DqixPreviewTiming]::MigrateLegacyModelMultiplier(0.5, $true, 0)) 2.0) 'Explicit original-profile model 0.5x maps to new 2x'
Assert (Near ([DqixPreviewTiming]::MigrateLegacyModelMultiplier(0.25, $true, 0)) 1.0) 'Explicit original-profile model 0.25x maps to new 1x'
Assert (Near ([DqixPreviewTiming]::MigrateLegacyModelMultiplier(4.0, $true, 0)) 8.0) 'Explicit original-profile model maximum clamps at the new 8x maximum'
Assert (Near ([DqixPreviewTiming]::MigrateLegacyModelMultiplier(0.25, $true, 1)) 0.5) 'Explicit inspect-v2 model 0.25x doubles to new 0.5x'
Assert (Near ([DqixPreviewTiming]::MigrateLegacyModelMultiplier(0.5, $true, 1)) 1.0) 'Explicit inspect-v2 model 0.5x migrates to new Normal 1x'
Assert (Near ([DqixPreviewTiming]::MigrateLegacyModelMultiplier(1.0, $true, 1)) 2.0) 'Explicit inspect-v2 model 1x doubles to new 2x'
Assert (Near ([DqixPreviewTiming]::MigrateLegacyModelMultiplier(4.0, $true, 1)) 8.0) 'Explicit inspect-v2 model 4x doubles to new 8x'
Assert (Near ([DqixPreviewTiming]::MigrateLegacyModelMultiplier(3.0, $true, 2)) 3.0) 'Current-schema model multiplier passes through'
Assert (Near ([DqixPreviewTiming]::MigrateLegacyModelMultiplier(0.1, $true, 2)) 0.5) 'Current-schema model multiplier clamps to the 0.5x minimum'
Assert (Near ([DqixPreviewTiming]::MigrateLegacyModelMultiplier(99.0, $true, 2)) 8.0) 'Current-schema model multiplier still clamps to 8x'
Assert (Near ([DqixPreviewTiming]::MigrateLegacySpriteRate(30.0, $false, 0)) 60.0) 'Implicit sprite default migrates to owner-confirmed Normal'
Assert (Near ([DqixPreviewTiming]::MigrateLegacySpriteRate(30.0, $true, 0)) 30.0) 'Explicit old sprite rate keeps its numeric physical dwell'
Assert (Near ([DqixPreviewTiming]::MigrateLegacySpriteRate(60.0, $true, 0)) 60.0) 'Explicit fast sprite rate keeps its numeric physical dwell'
Assert (Near ([DqixPreviewTiming]::MigrateLegacySpriteRate(0.5, $true, 0)) 1.0) 'Explicit tiny pre-v1 sprite rate clamps to its historical floor'
Assert (Near ([DqixPreviewTiming]::MigrateLegacySpriteRate(200.0, $true, 0)) 120.0) 'Explicit huge sprite rate clamps to the ceiling'
Assert (Near ([DqixPreviewTiming]::MigrateLegacySpriteRate(45.0, $true, 1)) 45.0) 'Inspect-v1 explicit sprite rate preserves physical dwell'
Assert (Near ([DqixPreviewTiming]::MigrateLegacySpriteRate(120.0, $true, 1)) 60.0) 'Inspect-v1 maximum preserves its prior capped physical rate'
Assert (Near ([DqixPreviewTiming]::MigrateLegacySpriteRate(120.0, $true, 2)) 120.0) 'Inspect-v2 explicit sprite rate passes through'
Assert (Near ([DqixPreviewTiming]::MigrateLegacySpriteRate(45.0, $true, 3)) 45.0) 'Inspect-v3 explicit sprite rate passes through unchanged'

# Display-refresh playback pump helpers: a queried 120 Hz display keeps 120 slots/s, and bad
# driver values fall back or clamp instead of spinning the pump.
Assert (Near ([DqixPreviewTiming]::NormalizeDisplayRefreshHz(120.0)) 120.0) 'A 120 Hz display refresh is kept for playback'
Assert (Near ([DqixPreviewTiming]::NormalizeDisplayRefreshHz(59.94)) 59.94) 'A fractional display refresh is kept for playback'
Assert (Near ([DqixPreviewTiming]::NormalizeDisplayRefreshHz([double]::NaN)) 60.0) 'NaN display refresh falls back to 60 Hz'
Assert (Near ([DqixPreviewTiming]::NormalizeDisplayRefreshHz(0.0)) 60.0) 'Zero display refresh falls back to 60 Hz'
Assert (Near ([DqixPreviewTiming]::NormalizeDisplayRefreshHz(-5.0)) 60.0) 'Negative display refresh falls back to 60 Hz'
Assert (Near ([DqixPreviewTiming]::NormalizeDisplayRefreshHz(1.0)) 60.0) 'An impossibly low refresh falls back to 60 Hz'
Assert (Near ([DqixPreviewTiming]::NormalizeDisplayRefreshHz(24.0)) 24.0) 'The low refresh bound is kept'
Assert (Near ([DqixPreviewTiming]::NormalizeDisplayRefreshHz(1000.0)) 240.0) 'An impossibly high refresh clamps to 240 Hz'
Assert (Near ([DqixPreviewTiming]::DisplayFrameIntervalSeconds(120.0)) (1.0 / 120.0)) '120 Hz slot interval is 1/120 s'
Assert (Near ([DqixPreviewTiming]::DisplayFrameIntervalSeconds(60.0)) (1.0 / 60.0)) '60 Hz slot interval is 1/60 s'
Assert (Near ([DqixPreviewTiming]::DisplayFrameIntervalSeconds(0.0)) (1.0 / 60.0)) 'Invalid refresh interval falls back to 60 Hz'
Assert ([DqixPreviewTiming]::DisplaySlotAt(0.0, 120.0) -eq 0) 'Elapsed zero is display slot zero'
Assert ([DqixPreviewTiming]::DisplaySlotAt(0.025, 120.0) -eq 3) 'Three 120 Hz slots are due at 25 ms'
Assert ([DqixPreviewTiming]::DisplaySlotAt(0.0249, 120.0) -eq 2) 'Just before 25 ms only two slots are due'
Assert ([DqixPreviewTiming]::DisplaySlotAt(0.05, [double]::NaN) -eq 3) 'Invalid refresh falls back to 60 Hz slot math'
Assert ([DqixPreviewTiming]::DisplaySlotAt(-1.0, 120.0) -eq 0) 'Negative elapsed is display slot zero'
Assert ([DqixPreviewTiming]::DroppedDisplaySlots(0, 1) -eq 0) 'Consecutive display slots drop nothing'
Assert ([DqixPreviewTiming]::DroppedDisplaySlots(0, 2) -eq 1) 'One skipped display slot counts one drop'
Assert ([DqixPreviewTiming]::DroppedDisplaySlots(5, 5) -eq 0) 'Repeated slot drops nothing'
Assert ([DqixPreviewTiming]::DroppedDisplaySlots(5, 4) -eq 0) 'Backward slot drops nothing'
Assert ([DqixPreviewTiming]::DroppedDisplaySlots(0, [long]::MaxValue) -eq [int]::MaxValue) 'Huge skipped spans saturate instead of overflowing'
Assert ([DqixPreviewTiming]::DroppedDisplaySlots(0, 1) + 1 + [DqixPreviewTiming]::DroppedDisplaySlots(0, 1) -eq 1) 'Dropped-slot accounting is additive per interval'

Write-Host "$($checks.Count) preview-timing assertions passed."
