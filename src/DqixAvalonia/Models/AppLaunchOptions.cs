namespace DqixAvalonia.Models;

/// <summary>Launch options. They are also useful for reproducible screenshots and tests.</summary>
public sealed class AppLaunchOptions
{
    public string? WorkspacePath { get; private set; }
    public string? PreferencesPath { get; private set; }
    public string? InitialCategory { get; private set; }
    public string? InitialSelectionId { get; private set; }
    public string? InitialModelContextName { get; private set; }
    public string? InitialSearch { get; private set; }
    public string? InitialTab { get; private set; }
    public string? DiagnosticsPath { get; private set; }
    public string? PerfDiagnosticsPath { get; private set; }
    public int? WindowWidth { get; private set; }
    public int? WindowHeight { get; private set; }

    public static AppLaunchOptions Parse(IReadOnlyList<string> args)
    {
        var options = new AppLaunchOptions();
        options.PerfDiagnosticsPath = Environment.GetEnvironmentVariable("DQIX_AVALONIA_PERF_DIAGNOSTICS");
        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            string? value = null;
            var eq = arg.IndexOf('=');
            if (eq > 0)
            {
                value = arg[(eq + 1)..];
                arg = arg[..eq];
            }

            string? NextValue()
            {
                if (value is not null)
                {
                    return value;
                }

                if (i + 1 < args.Count)
                {
                    return args[++i];
                }

                return null;
            }

            switch (arg.ToLowerInvariant())
            {
                case "--workspace":
                    options.WorkspacePath = NextValue();
                    break;
                case "--prefs":
                case "--preferences":
                    options.PreferencesPath = NextValue();
                    break;
                case "--category":
                    options.InitialCategory = NextValue();
                    break;
                case "--select":
                    options.InitialSelectionId = NextValue();
                    break;
                case "--open":
                    var target = NextValue();
                    var separator = target?.IndexOf(':') ?? -1;
                    if (separator > 0 && separator < target!.Length - 1
                        && string.Equals(target[..separator], "models", StringComparison.OrdinalIgnoreCase))
                    {
                        options.InitialCategory = "models";
                        options.InitialModelContextName = target[(separator + 1)..];
                    }
                    break;
                case "--search":
                    options.InitialSearch = NextValue();
                    break;
                case "--tab":
                    options.InitialTab = NextValue();
                    break;
                case "--diag":
                    options.DiagnosticsPath = NextValue();
                    break;
                case "--perf":
                    options.PerfDiagnosticsPath = NextValue();
                    break;
                case "--width":
                    if (int.TryParse(NextValue(), out var w) && w > 900)
                    {
                        options.WindowWidth = w;
                    }
                    break;
                case "--height":
                    if (int.TryParse(NextValue(), out var h) && h > 600)
                    {
                        options.WindowHeight = h;
                    }
                    break;
            }
        }

        return options;
    }
}
