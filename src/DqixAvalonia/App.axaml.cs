using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
#if WINDOWS
using Dqix.Preparation;
#endif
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
#if WINDOWS
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var options = AppLaunchOptions.Parse(desktop.Args ?? Array.Empty<string>());
            var preferencesService = new PreferencesService(options.PreferencesPath);
            var preferences = preferencesService.Load();
            var location = WorkspaceDiscovery.Locate(options.WorkspacePath, preferences.LastWorkspace);

            // A prepared workspace keeps the existing one-step startup path. When the launcher has
            // supplied a new or empty folder, reuse the Desktop preparation screen and service so the
            // portable app has the same ROM validation, transaction handling and stage progress as the
            // established preparation flow.
            if (!location.IsAvailable)
            {
                var suggestedWorkspace = location.AttemptedPath
                    ?? options.WorkspacePath
                    ?? preferences.LastWorkspace
                    ?? string.Empty;
                using var picker = new RomPicker(AppContext.BaseDirectory, suggestedWorkspace);
                if (picker.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    location = WorkspaceDiscovery.LocateAfterPreparation(picker.WorkspacePath, picker.PreparedBuildDirectory);
                    if (!string.IsNullOrWhiteSpace(picker.PreparedBuildDirectory))
                    {
                        try
                        {
                            Dqix.Working.DqixSemanticIndexService.Ensure(picker.PreparedBuildDirectory, false);
                        }
                        catch (Exception error)
                        {
                            location = new WorkspaceLocation
                            {
                                AttemptedPath = picker.WorkspacePath,
                                Source = "first-run preparation",
                                Error = "The workspace was prepared, but its Monster and Equipment catalog could not be finished: " + error.Message
                            };
                        }
                    }
                }
            }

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
#else
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime)
        {
            throw new PlatformNotSupportedException(
                "The net10.0 target cannot start ROM preparation or the current model, map, and texture services yet. " +
                "Use the Windows target until those Desktop dependencies move into DqixCore; no Windows Forms ROM picker is available here.");
        }
#endif

        base.OnFrameworkInitializationCompleted();
    }

}
