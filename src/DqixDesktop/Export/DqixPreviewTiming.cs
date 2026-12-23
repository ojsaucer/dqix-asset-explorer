using System;

// Shared inspection-timing profile for model and sprite previews (M1).
//
// One versioned profile plus a user multiplier u (UI default and Normal are
// both u=1). Authored source timestamps/ticks are never rewritten; the profile
// only maps wall-clock time to a source position for inspection:
//
// - Models: sourceSeconds = startSourceSeconds + elapsedWallSeconds * 0.5 * u.
//   New 1x therefore plays at half the previous speed: new 2x matches old 1x
//   and new 0.5x matches old 0.25x. This is an owner-requested inspection
//   baseline, not newly established native game timing. Source rate and the
//   effective inspection rate are reported as distinct fields.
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
    public const string ProfileVersion = "inspect-v2";
    public const string TimingNote = "approximate inspection timing, not native tick proof";
    public const int TimingSchemaVersion = 2;
    // The owner-requested sprite profile change does not alter model timing.
    public const int ModelTimingSchemaVersion = 1;

    // Models advance source time at half the authored rate at Normal.
    public const double ModelInspectionScale = 0.5;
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

    public const double MinUserMultiplier = 0.25;
    public const double MaxUserMultiplier = 4.0;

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
    // A measured 60 Hz source at Normal inspects at 30 Hz effective; the
    // source is never relabelled as a 30 Hz source.
    public static double ModelEffectiveRate(double sourceRate, double userMultiplier)
    {
        if (!(sourceRate > 0)) return 0;
        return sourceRate * ModelInspectionScale * ClampUserMultiplier(userMultiplier);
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

    // Implicit speed always moves to the owner-confirmed new Normal. v0 is the
    // original UI profile, v1 is inspect-v1 (15/s with a 4x effective cap), and
    // v2 is this 60/s, 8x profile. Explicit values preserve their old effective
    // wall-clock rate where that rate was previously clamped.
    public static double MigrateLegacyModelMultiplier(double storedFactor, bool wasExplicit, int storedSchemaVersion)
    {
        if (storedSchemaVersion >= ModelTimingSchemaVersion)
            return ClampUserMultiplier(storedFactor);
        if (!wasExplicit) return 1.0;
        return ClampUserMultiplier(storedFactor * 2.0);
    }

    public static double MigrateLegacySpriteRate(double storedUpdatesPerSecond, bool wasExplicit, int storedSchemaVersion)
    {
        if (storedSchemaVersion >= TimingSchemaVersion)
            return Math.Max(SpriteInspectionTicksPerSecond * SpriteMinUserMultiplier,
                Math.Min(SpriteInspectionTicksPerSecond * SpriteMaxUserMultiplier, storedUpdatesPerSecond));
        if (!wasExplicit) return SpriteInspectionTicksPerSecond;
        if (storedSchemaVersion == 1)
            return Math.Max(SpritePriorInspectionTicksPerSecond * MinUserMultiplier,
                Math.Min(SpritePriorInspectionTicksPerSecond * MaxUserMultiplier, storedUpdatesPerSecond));
        return Math.Max(1.0, Math.Min(120.0, storedUpdatesPerSecond));
    }
}
