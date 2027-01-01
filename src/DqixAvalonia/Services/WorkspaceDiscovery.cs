using System.Text.Json;

namespace DqixAvalonia.Services;

public static class WorkspaceDiscovery
{
    public const string EnvironmentVariable = "DQIX_WORKSPACE";
    private const string AppDataFolder = "DQIXAssetExplorer";
    private const string LastWorkspaceFile = "dqix-last-workspace.json";

    public static WorkspaceLocation Locate(string? explicitPath, string? rememberedFromPreferences)
    {
        if (!string.IsNullOrWhiteSpace(explicitPath))
        {
            return Validate(explicitPath, "--workspace");
        }

        var env = Environment.GetEnvironmentVariable(EnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(env))
        {
            return Validate(env, EnvironmentVariable);
        }

        if (!string.IsNullOrWhiteSpace(rememberedFromPreferences) && Directory.Exists(rememberedFromPreferences))
        {
            var remembered = Validate(rememberedFromPreferences, "saved preferences");
            if (remembered.IsAvailable)
            {
                return remembered;
            }
        }

        var legacy = ReadLegacyLastWorkspace();
        if (!string.IsNullOrWhiteSpace(legacy))
        {
            var location = Validate(legacy, "saved workspace record");
            if (location.IsAvailable)
            {
                return location;
            }
        }

        return new WorkspaceLocation
        {
            Error = "No prepared workspace is selected. Start the app with --workspace <path>, set DQIX_WORKSPACE, or open a workspace in the existing explorer first."
        };
    }

    /// <summary>
    /// Resolves the folder returned by first-run preparation. A newly prepared build is the
    /// catalog root; when the picker returns an existing workspace, PreparedBuildDirectory is
    /// empty and the selected workspace path retains its existing discovery behavior.
    /// </summary>
    public static WorkspaceLocation LocateAfterPreparation(string? selectedWorkspace, string? preparedBuildDirectory)
    {
        var path = string.IsNullOrWhiteSpace(preparedBuildDirectory) ? selectedWorkspace : preparedBuildDirectory;
        return Locate(path, null);
    }

    private static WorkspaceLocation Validate(string path, string source)
    {
        try
        {
            var root = Path.GetFullPath(path.Trim().Trim('"'));
            if (!Directory.Exists(root))
            {
                return new WorkspaceLocation { AttemptedPath = root, Error = $"Workspace folder not found: {root}", Source = source };
            }

            var hasCatalog = File.Exists(Path.Combine(root, "TEXTURE_LIBRARY", "assets.csv"))
                || File.Exists(Path.Combine(root, "TEXTURE_EXPORT", "files.csv"))
                || File.Exists(Path.Combine(root, "SEMANTIC_INDEX", "semantic-index.json"))
                || File.Exists(Path.Combine(root, "FONT_MASK_LIBRARY", "manifest.json"));

            if (!hasCatalog)
            {
                return new WorkspaceLocation
                {
                    AttemptedPath = root,
                    Error = $"This folder has no prepared resource catalogs: {root}",
                    Source = source
                };
            }

            return new WorkspaceLocation { Root = root, AttemptedPath = root, Source = source };
        }
        catch (Exception ex)
        {
            return new WorkspaceLocation { AttemptedPath = path, Error = $"Workspace path is not valid: {ex.Message}", Source = source };
        }
    }

    private static string? ReadLegacyLastWorkspace()
    {
        try
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var file = Path.Combine(local, AppDataFolder, LastWorkspaceFile);
            if (!File.Exists(file))
            {
                return null;
            }

            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            if (doc.RootElement.TryGetProperty("Kind", out var kind)
                && string.Equals(kind.GetString(), "dqix-last-workspace", StringComparison.Ordinal)
                && doc.RootElement.TryGetProperty("Workspace", out var workspace))
            {
                return workspace.GetString();
            }
        }
        catch
        {
            // A missing or unreadable record only means no workspace is remembered.
        }

        return null;
    }
}
