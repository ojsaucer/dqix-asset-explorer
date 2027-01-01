using System.Text.Json;
using Avalonia.Input;

namespace DqixAvalonia.Controls;

public enum AnimationControlAction { None, TogglePlayback, PreviousFrame, NextFrame, FirstFrame, LastFrame, ToggleLoop, FitModel, SelectClip }
public readonly record struct AnimationControlShortcut(AnimationControlAction Action, int ClipIndex = -1);

/// <summary>Keyboard and timeline rules shared by the monster host and ROM-free control tests.</summary>
public static class AnimationPlaybackControls
{
    public static AnimationControlShortcut Resolve(Key key, bool textInputFocused, KeyModifiers modifiers = KeyModifiers.None)
    {
        if (textInputFocused || modifiers != KeyModifiers.None) return new(AnimationControlAction.None);
        return key switch
        {
            Key.Space => new(AnimationControlAction.TogglePlayback),
            Key.Left => new(AnimationControlAction.PreviousFrame),
            Key.Right => new(AnimationControlAction.NextFrame),
            Key.Home => new(AnimationControlAction.FirstFrame),
            Key.End => new(AnimationControlAction.LastFrame),
            Key.L => new(AnimationControlAction.ToggleLoop),
            Key.F => new(AnimationControlAction.FitModel),
            Key.D1 or Key.NumPad1 => new(AnimationControlAction.SelectClip, 0),
            Key.D2 or Key.NumPad2 => new(AnimationControlAction.SelectClip, 1),
            Key.D3 or Key.NumPad3 => new(AnimationControlAction.SelectClip, 2),
            Key.D4 or Key.NumPad4 => new(AnimationControlAction.SelectClip, 3),
            Key.D5 or Key.NumPad5 => new(AnimationControlAction.SelectClip, 4),
            Key.D6 or Key.NumPad6 => new(AnimationControlAction.SelectClip, 5),
            Key.D7 or Key.NumPad7 => new(AnimationControlAction.SelectClip, 6),
            Key.D8 or Key.NumPad8 => new(AnimationControlAction.SelectClip, 7),
            Key.D9 or Key.NumPad9 => new(AnimationControlAction.SelectClip, 8),
            _ => new(AnimationControlAction.None)
        };
    }

    public static int StepFrame(int frame, int delta, int frameCount)
        => frameCount <= 0 ? 0 : Math.Clamp(frame + delta, 0, frameCount - 1);

    public static string PlayButtonText(bool isAnimating) => isAnimating ? "Pause" : "Play";
    public static bool ToggleLoop(bool isLooping) => !isLooping;
    public static bool ShouldPlayAppearThenStand(bool enabled) => enabled;

    public static string FrameText(int frame, int frameCount)
        => frameCount <= 0 ? "Frame 0 / 0" : $"Frame {Math.Clamp(frame + 1, 1, frameCount)} / {frameCount}";

    public static string TimeText(double timeSeconds, double durationSeconds)
        => $"{Math.Max(0, timeSeconds):0.00} / {Math.Max(0, durationSeconds):0.00} s";

    /// <summary>Exports the exact decoded joint tracks exposed by the selected playable clip.</summary>
    public static string? ExportClip(DqixModelClip? clip, string destination, out string reason)
    {
        reason = "";
        if (clip is null || clip.Tracks is not { Count: > 0 }) return Refuse("The selected clip has no verified decoded joint tracks.", out reason);
        if (string.IsNullOrWhiteSpace(destination)) return Refuse("Choose a clip export destination.", out reason);
        foreach (var track in clip.Tracks)
        {
            if (track is null || track.Times is null || track.Frames is null || track.Times.Length == 0 || track.Times.Length != track.Frames.Length)
                return Refuse("A clip track has incomplete time or pose samples.", out reason);
            if (track.Times.Any(time => !double.IsFinite(time))) return Refuse("A clip track contains a non-finite time value.", out reason);
        }
        var document = new
        {
            format = "dqix-decoded-animation-clip-v1",
            name = clip.Name,
            durationSeconds = clip.Duration,
            tracks = clip.Tracks.Select(track => new
            {
                joint = track.Joint,
                timesSeconds = track.Times,
                matrices = track.Frames.Select(matrix => new[] { matrix.M11, matrix.M12, matrix.M13, matrix.M14,
                    matrix.M21, matrix.M22, matrix.M23, matrix.M24, matrix.M31, matrix.M32, matrix.M33, matrix.M34,
                    matrix.OffsetX, matrix.OffsetY, matrix.OffsetZ, matrix.M44 })
            })
        };
        var fullPath = Path.GetFullPath(destination);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        var created = false;
        try
        {
            using var stream = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            created = true;
            JsonSerializer.Serialize(stream, document, new JsonSerializerOptions { WriteIndented = true });
            reason = "Exported the selected decoded clip tracks as JSON.";
            return fullPath;
        }
        catch
        {
            if (created && File.Exists(fullPath)) File.Delete(fullPath);
            throw;
        }
    }

    private static string? Refuse(string message, out string reason) { reason = message; return null; }
}
