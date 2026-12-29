using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using DqixAvalonia.Models;
using DqixAvalonia.Services;
using DqixAvalonia.ViewModels;
using DqixAvalonia.Views;

namespace DqixAvalonia;

public partial class App : Application
{
    private WorkspaceThumbnailService? _thumbnails;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var options = AppLaunchOptions.Parse(desktop.Args ?? Array.Empty<string>());
            var preferencesService = new PreferencesService(options.PreferencesPath);
            var preferences = preferencesService.Load();
            var location = WorkspaceDiscovery.Locate(options.WorkspacePath, preferences.LastWorkspace);

            _thumbnails = new WorkspaceThumbnailService(location.Root);
            var catalog = new PreparedWorkspaceCatalogService(location.Root);
            var viewModel = new MainWindowViewModel(catalog, _thumbnails, preferencesService, preferences, location, options,
                newLocation =>
                {
                    _thumbnails?.Dispose();
                    _thumbnails = new WorkspaceThumbnailService(newLocation.Root);
                    return (new PreparedWorkspaceCatalogService(newLocation.Root), _thumbnails);
                });
            desktop.MainWindow = new MainWindow(viewModel);
            desktop.Exit += (_, _) => _thumbnails?.Dispose();
        }

        base.OnFrameworkInitializationCompleted();
    }

}
