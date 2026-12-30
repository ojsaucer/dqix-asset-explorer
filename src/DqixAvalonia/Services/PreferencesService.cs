using System.Text.Json;
using DqixAvalonia.Models;

namespace DqixAvalonia.Services;

public sealed class PreferencesService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _path;
    private readonly object _gate = new();

    public PreferencesService(string? explicitPath)
    {
        if (!string.IsNullOrWhiteSpace(explicitPath))
        {
            _path = Path.GetFullPath(explicitPath);
        }
        else
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            _path = Path.Combine(local, "DQIXAssetExplorerAvalonia", "preferences.json");
        }
    }

    public string FilePath => _path;

    public AppPreferences Load()
    {
        try
        {
            if (File.Exists(_path))
            {
                var json = File.ReadAllText(_path);
                var preferences = JsonSerializer.Deserialize<AppPreferences>(json, JsonOptions);
                if (preferences is not null)
                {
                    preferences.FavoriteIds ??= new List<string>();
                    preferences.RecentIds ??= new List<string>();
                    return preferences;
                }
            }
        }
        catch
        {
            // Bad preferences must never block startup.
        }

        return new AppPreferences();
    }

    public void Save(AppPreferences preferences)
    {
        try
        {
            lock (_gate)
            {
                var directory = Path.GetDirectoryName(_path);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                var json = JsonSerializer.Serialize(preferences, JsonOptions);
                File.WriteAllText(_path, json);
            }
        }
        catch
        {
            // Preferences are best-effort; do not crash the shell if the folder is read-only.
        }
    }
}
