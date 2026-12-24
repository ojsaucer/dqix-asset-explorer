using System;

// Shared inspection-timing profile for model and sprite previews (M1).
//
// One versioned profile plus a user multiplier u (UI default and Normal are
// both u=1). Authored source timestamps/ticks are never rewritten; the profile
// only maps wall-clock time to a source position for inspection:
//
// - Models: sourceSeconds = startSourceSeconds + elapsedWallSeconds * 0.25 * u.
//   New 1x therefore plays the speed that the UI showed as 0.5x in inspect-v2:
//   new 1x matches old 0.5x, new 2x matches old 1x, new 4x matches old 2x,
//   new 8x matches old 4x and new 0.5x matches old 0.25x. Smooth and stepped
//   display sampling share this source-time speed; smooth only interpolates
//   between source keys at the display refresh. This is an owner-requested
//   inspection baseline, not newly established native game timing. Source rate
//   and the effective inspection rate are reported as distinct fields.
// - Sprites: after owner playback review, the inspection baseline is 60 * u
//   ticks/s (current 4x becomes new Normal) with a bounded 8x maximum.
//   DurationTicks records keep their raw unsigned source values and
//   the strict elapsed > duration step rule, link order and terminal holds
//   are preserved. No milliseconds conversion is claimed.
//
// Timers request repaint; they never define animation time. Callers anchor a
// monotonic clock (Stopwatch) and re-anchor it on pause/resume, seek, speed
// change, clip change and tab suspension so stalled ticks cannot accumulate
// drift or jumps. All timing stays marked approximate.
public static class DqixPreviewTiming
{
    // Versioned inspection profile. Future natively verified timing uses a new
    // profile version, never a hidden blanket correction of this one.
    public const string ProfileVersion = "inspect-v3";
    public const string TimingNote = "approximate inspection timing, not native tick proof";
    public const int TimingSchemaVersion = 3;
    // Model multipliers changed with inspect-v3; the sprite rate baseline did not.
    public const int ModelTimingSchemaVersion = 2;

    // Models advance source time at a quarter of the authored rate at Normal, which is
    // the rate inspect-v2 showed as 0.5x.
    public const double ModelInspectionScale = 0.25;
    // Owner-reported current 4x is the new Normal. Previous inspect-v1 was 15/s;
    // the pre-rebase profile baseline was 30/s. Neither is claimed as native timing.
    public const double SpriteInspectionTicksPerSecond = 60.0;
    public const double SpritePriorInspectionTicksPerSecond = 15.0;
    public const double SpriteLegacyTicksPerSecond = 30.0;
    public const double SpriteMinUserMultiplier = 0.25;
    public const double SpriteMaxUserMultiplier = 8.0;
    // Display cadence target, independent of source key density and speed.
    public const double DisplayTargetHz = 60.0;
    public const int DisplayIntervalMilliseconds = 16;
    // A real display refresh is queried at playback time and clamped to a safe animation range.
    public const double MinPlaybackDisplayHz = 24.0;
    public const double MaxPlaybackDisplayHz = 240.0;
    // Multipliers that inspect-v1 clamped explicit sprite rates to; kept so the
    // sprite migration keeps its historical physical bounds after model changes.
    const double InspectV1MinUserMultiplier = 0.25;
    const double InspectV1MaxUserMultiplier = 4.0;

    // Invalid or missing refresh data falls back to the existing 60 Hz profile target. Values
    // outside the bounded range are clamped so a bad driver value cannot spin the pump.
    public static double NormalizeDisplayRefreshHz(double hz)
    {
        if (double.IsNaN(hz) || double.IsInfinity(hz) || hz < MinPlaybackDisplayHz) return DisplayTargetHz;
        if (hz > MaxPlaybackDisplayHz) return MaxPlaybackDisplayHz;
        return hz;
    }

    public static double DisplayFrameIntervalSeconds(double hz)
    {
        return 1.0 / NormalizeDisplayRefreshHz(hz);
    }

    // Display slot for an elapsed wall time: slot n is due at n / hz seconds.
    public static long DisplaySlotAt(double elapsedSeconds, double hz)
    {
        if (!(elapsedSeconds > 0)) return 0;
        double slot = Math.Floor(elapsedSeconds * NormalizeDisplayRefreshHz(hz));
        if (slot <= 0) return 0;
        if (slot > long.MaxValue) return long.MaxValue;
        return (long)slot;
    }

    // Slots skipped between two ticks that reached the UI (coalesced pump ticks).
    public static int DroppedDisplaySlots(long previousSlot, long currentSlot)
    {
        if (currentSlot <= previousSlot) return 0;
        long skipped = currentSlot - previousSlot - 1;
        return skipped > int.MaxValue ? int.MaxValue : (int)skipped;
    }

    public const double MinUserMultiplier = 0.5;
    public const double MaxUserMultiplier = 8.0;

    public static double ClampUserMultiplier(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) return 1.0;
        if (value < MinUserMultiplier) return MinUserMultiplier;
        if (value > MaxUserMultiplier) return MaxUserMultiplier;
        return value;
    }

    // Models: fractional source position after elapsedWallSeconds of wall time.
    public static double ModelSourceSeconds(double startSourceSeconds, double elapsedWallSeconds, double userMultiplier)
    {
        if (!(startSourceSeconds >= 0)) return 0;
        if (!(elapsedWallSeconds > 0)) return startSourceSeconds;
        return startSourceSeconds + elapsedWallSeconds * ModelInspectionScale * ClampUserMultiplier(userMultiplier);
    }

    // Half-open loop interval [0, duration): the endpoint is never duplicated,
    // so preview and export agree on loop wrapping with no invented seam blend.
    public static double ModelWrapTime(double sourceSeconds, double durationSeconds)
    {
        if (!(durationSeconds > 0)) return Math.Max(0, sourceSeconds);
        double wrapped = sourceSeconds % durationSeconds;
        if (wrapped < 0) wrapped += durationSeconds;
        return wrapped;
    }

    // Integer source-frame label for a fractional source time. Authored keys
    // stay exact; smooth mode still poses at the fractional time itself.
    // Clamped in the double domain so very large times cannot overflow the
    // integer cast and wrap to a wrong frame; production callers wrap loop
    // time half-open before quantizing, so this is a backstop only.
    public static int ModelQuantizeFrame(double sourceSeconds, double sourceRate, int frames)
    {
        if (!(sourceRate > 0) || frames <= 0) return 0;
        double exact = Math.Floor(sourceSeconds * sourceRate + 1e-6);
        if (!(exact >= 0)) return 0;
        if (exact >= (double)frames) return frames - 1;
        return (int)exact;
    }

    // Effective inspection rate beside the untouched authored source rate.
    // A measured 60 Hz source at Normal inspects at 15 Hz effective; the
    // source is never relabelled as a 15 Hz source.
    public static double ModelEffectiveRate(double sourceRate, double userMultiplier)
    {
        if (!(sourceRate > 0)) return 0;
        return sourceRate * ModelInspectionScale * ClampUserMultiplier(userMultiplier);
    }

    // Wall-clock seconds one source clip span plays at the selected model speed.
    // The displayed clip duration uses this so it matches the selected speed.
    public static double ModelPlaybackDuration(double sourceDurationSeconds, double userMultiplier)
    {
        if (!(sourceDurationSeconds > 0)) return 0;
        return sourceDurationSeconds / (ModelInspectionScale * ClampUserMultiplier(userMultiplier));
    }

    // Sprites: inspection ticks per wall second at multiplier u.
    public static double SpriteTicksPerSecond(double userMultiplier)
    {
        return SpriteInspectionTicksPerSecond * ClampSpriteMultiplier(userMultiplier);
    }

    public static double ClampSpriteMultiplier(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) return 1.0;
        if (value < SpriteMinUserMultiplier) return SpriteMinUserMultiplier;
        if (value > SpriteMaxUserMultiplier) return SpriteMaxUserMultiplier;
        return value;
    }

    public static double SpriteTicksFromWallSeconds(double wallSeconds, double userMultiplier)
    {
        if (!(wallSeconds > 0)) return 0;
        return wallSeconds * SpriteTicksPerSecond(userMultiplier);
    }

    // Per-step dwell for bounded inspection playback. DurationTicks is the raw
    // source value; the display profile maps it to the new approximate 60/s Normal.
    public static double SpriteStepDurationSeconds(uint durationTicks, double userMultiplier)
    {
        return ((double)durationTicks + 1.0) / SpriteTicksPerSecond(userMultiplier);
    }

    // Strict elapsed > duration, matching the pinned runtime comparison. An
    // elapsed count exactly equal to the stored duration does not advance.
    public static bool SpriteElapsedExceedsDuration(double elapsedTicks, uint durationTicks)
    {
        if (!(elapsedTicks >= 0)) return false;
        return elapsedTicks > (double)durationTicks;
    }

    // Link-order step rule with terminal holds preserved: a self-link ends the
    // run and a non-looping clip stops instead of wrapping to step 0.
    public static bool SpriteContinuePlayback(int nextStepIndex, int currentStepIndex, bool loop)
    {
        if (nextStepIndex == currentStepIndex) return false;
        if (!loop && nextStepIndex == 0) return false;
        return true;
    }

    public static double SpriteMultiplierFromRate(double updatesPerSecond)
    {
        if (!(updatesPerSecond > 0) || double.IsNaN(updatesPerSecond) || double.IsInfinity(updatesPerSecond)) return 1.0;
        return ClampSpriteMultiplier(updatesPerSecond / SpriteInspectionTicksPerSecond);
    }

    public static double SpriteRateFromMultiplier(double userMultiplier)
    {
        return SpriteTicksPerSecond(userMultiplier);
    }

    // Implicit speed always moves to the new Normal (1x). Schema 0 is the original
    // UI profile (Normal advanced at source rate), schema 1 covers inspect-v1 and
    // inspect-v2 (Normal at 0.5x source), and schema 2 is inspect-v3 (Normal at 0.25x
    // source, the speed inspect-v2 labelled 0.5x). Explicit values keep their old
    // physical wall-clock speed where the new 0.5x..8x range allows it, so schema 0
    // doubles twice and schema 1 doubles once.
    public static double MigrateLegacyModelMultiplier(double storedFactor, bool wasExplicit, int storedSchemaVersion)
    {
        if (storedSchemaVersion >= ModelTimingSchemaVersion)
            return ClampUserMultiplier(storedFactor);
        if (!wasExplicit) return 1.0;
        if (storedSchemaVersion <= 0) return ClampUserMultiplier(storedFactor * 4.0);
        return ClampUserMultiplier(storedFactor * 2.0);
    }

    public static double MigrateLegacySpriteRate(double storedUpdatesPerSecond, bool wasExplicit, int storedSchemaVersion)
    {
        if (storedSchemaVersion >= TimingSchemaVersion)
            return Math.Max(SpriteInspectionTicksPerSecond * SpriteMinUserMultiplier,
                Math.Min(SpriteInspectionTicksPerSecond * SpriteMaxUserMultiplier, storedUpdatesPerSecond));
        if (!wasExplicit) return SpriteInspectionTicksPerSecond;
        // inspect-v2 (schema 2) already used the 60/s baseline and its 0.25x..8x range.
        if (storedSchemaVersion == 2)
            return Math.Max(SpriteInspectionTicksPerSecond * SpriteMinUserMultiplier,
                Math.Min(SpriteInspectionTicksPerSecond * SpriteMaxUserMultiplier, storedUpdatesPerSecond));
        if (storedSchemaVersion == 1)
            return Math.Max(SpritePriorInspectionTicksPerSecond * InspectV1MinUserMultiplier,
                Math.Min(SpritePriorInspectionTicksPerSecond * InspectV1MaxUserMultiplier, storedUpdatesPerSecond));
        return Math.Max(1.0, Math.Min(120.0, storedUpdatesPerSecond));
    }
}
