using System.Reflection;
using System.Diagnostics;
using System.Text.Json;

namespace DqixAvalonia.Services;

/// <summary>Optional JSONL sink for real UI action timings. It is inert unless configured.</summary>
public static class UiPerformance
{
    private static readonly object Gate = new();
    private static readonly HashSet<string> Seen = new(StringComparer.Ordinal);
    private static string? _path;
    private static string _runId = "";
    private static string _appVersion = "unknown";
    private static string _commit = "unknown";

    public static bool Enabled => Volatile.Read(ref _path) is not null;

    public static Stopwatch? StartClock() => Enabled ? Stopwatch.StartNew() : null;

    public static double ElapsedMs(Stopwatch? clock) => clock?.Elapsed.TotalMilliseconds ?? 0;

    public static bool BeginCold(string key) => Enabled && IsCold(key);

    public static void Configure(string? outputPath, string? workspaceRoot)
    {
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            Volatile.Write(ref _path, null);
            return;
        }

        string fullPath;
        try { fullPath = Path.GetFullPath(outputPath.Trim().Trim('"')); }
        catch
        {
            Volatile.Write(ref _path, null);
            return;
        }
        if (IsInside(fullPath, workspaceRoot))
        {
            Volatile.Write(ref _path, null);
            return;
        }
        var extension = Path.GetExtension(fullPath);
        if (!string.Equals(extension, ".jsonl", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(extension, ".ndjson", StringComparison.OrdinalIgnoreCase))
        {
            Volatile.Write(ref _path, null);
            return;
        }

        try
        {
            var directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrWhiteSpace(directory)) Directory.CreateDirectory(directory);
            _runId = Guid.NewGuid().ToString("N");
            var assembly = Assembly.GetEntryAssembly() ?? typeof(UiPerformance).Assembly;
            _appVersion = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                ?? assembly.GetName().Version?.ToString() ?? "unknown";
            var plus = _appVersion.IndexOf('+');
            _commit = plus >= 0 && plus + 1 < _appVersion.Length ? _appVersion[(plus + 1)..] : "unknown";
            Volatile.Write(ref _path, fullPath);
        }
        catch
        {
            Volatile.Write(ref _path, null);
        }
    }

    public static bool IsCold(string key)
    {
        if (Volatile.Read(ref _path) is null) return false;
        lock (Gate) return Seen.Add(key);
    }

    public static void Record(string page, string pageId, string surface, string? fileType, string? fileExtension,
        string action, double elapsedMs, bool cold, int itemCount, string? outcome, string? detail)
    {
        var path = Volatile.Read(ref _path);
        if (path is null) return;
        try
        {
            var row = new
            {
                timestampUtc = DateTime.UtcNow.ToString("O", System.Globalization.CultureInfo.InvariantCulture),
                runId = _runId,
                page,
                pageId,
                surface,
                fileType,
                fileExtension,
                action,
                elapsedMs = Math.Round(Math.Max(0, elapsedMs), 3),
                temperature = cold ? "cold" : "warm",
                itemCount = Math.Max(0, itemCount),
                appVersion = _appVersion,
                commit = _commit,
                outcome,
                detail,
                recordId = (string?)null
            };
            var line = JsonSerializer.Serialize(row, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
            lock (Gate) File.AppendAllText(path, line + Environment.NewLine, new System.Text.UTF8Encoding(false));
        }
        catch
        {
            // Diagnostics must never change product behavior.
        }
    }

    private static bool IsInside(string fullPath, string? workspaceRoot)
    {
        if (string.IsNullOrWhiteSpace(workspaceRoot)) return false;
        try
        {
            var root = Path.GetFullPath(workspaceRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            return fullPath.StartsWith(root, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)
                || string.Equals(fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), root.TrimEnd(Path.DirectorySeparatorChar),
                    OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        }
        catch { return false; }
    }
}
