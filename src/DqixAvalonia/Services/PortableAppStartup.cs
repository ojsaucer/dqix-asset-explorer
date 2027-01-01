using DqixAvalonia.Models;
using DqixAvalonia.ViewModels;
using DqixAvalonia.Views;

namespace DqixAvalonia.Services;

/// <summary>Builds the prepared-workspace shell without invoking Windows preparation services.</summary>
public static class PortableAppStartup
{
    public sealed record Result(MainWindow Window, WorkspaceThumbnailService Thumbnails, WorkspaceLocation Location);

    public static Result Create(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var options = AppLaunchOptions.Parse(args);
        var preferencesService = new PreferencesService(options.PreferencesPath);
        var preferences = preferencesService.Load();
        var location = WorkspaceDiscovery.Locate(options.WorkspacePath, preferences.LastWorkspace);
        var thumbnails = new WorkspaceThumbnailService(location.Root);
        var catalog = new PreparedWorkspaceCatalogService(location.Root);
        var viewModel = new MainWindowViewModel(catalog, thumbnails, preferencesService, preferences, location, options);
        return new Result(new MainWindow(viewModel), thumbnails, location);
    }
}
