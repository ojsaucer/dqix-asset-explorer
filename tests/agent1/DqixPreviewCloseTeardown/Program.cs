using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using Dqix.Working;
using DqixAvalonia;
using DqixAvalonia.Controls;
using DqixAvalonia.Models;
using DqixAvalonia.Services;
using DqixAvalonia.ViewModels;
using DqixAvalonia.Views;
using Forms = System.Windows.Forms;

internal static class Program
{
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static int checks;

    static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("FAIL: " + message);
        checks++;
        Console.WriteLine("PASS: " + message);
    }

    static object Field(object instance, string name) =>
        instance?.GetType().GetField(name, Flags)?.GetValue(instance);

    static bool ReadBool(object instance, string name)
    {
        var value = instance?.GetType().GetProperty(name, Flags)?.GetValue(instance)
            ?? instance?.GetType().GetField(name, Flags)?.GetValue(instance);
        return value is bool boolean && boolean;
    }

    static string ReadString(object instance, string name) =>
        Convert.ToString(instance?.GetType().GetProperty(name, Flags)?.GetValue(instance)
            ?? instance?.GetType().GetField(name, Flags)?.GetValue(instance), CultureInfo.InvariantCulture) ?? "";

    static MonsterWorkflowNativeHost Host(MainWindow window) => Field(window, "_monsterWorkflowHost") as MonsterWorkflowNativeHost;
    static object Browser(MainWindow window) => Field(window, "_modelBrowser");
    static ModelViewport Viewport(MonsterWorkflowNativeHost host) => Field(host, "_viewport") as ModelViewport;

    static async Task WaitUntilAsync(Func<bool> predicate, TimeSpan timeout, string description, Func<string> status)
    {
        var deadline = DateTime.UtcNow + timeout;
        var nextStatus = DateTime.UtcNow;
        while (DateTime.UtcNow < deadline)
        {
            if (predicate()) return;
            if (DateTime.UtcNow >= nextStatus)
            {
                Console.WriteLine("WAIT|" + description + "|" + status());
                nextStatus = DateTime.UtcNow + TimeSpan.FromSeconds(10);
            }
            await Task.Delay(20);
            Forms.Application.DoEvents();
        }
        throw new TimeoutException("Timed out waiting for " + description + ". " + status());
    }

    static async Task<MonsterWorkflowNativeHost> WaitForLoadedPreviewAsync(MainWindow window, MainWindowViewModel viewModel, string modelCode, MonsterWorkflowNativeHost differentFrom)
    {
        await WaitUntilAsync(() =>
        {
            var host = Host(window);
            var browser = Browser(window);
            var viewport = host is null ? null : Viewport(host);
            return host is not null && host != differentFrom && browser is not null
                && ReadBool(browser, "IndexReady")
                && string.Equals(host.SelectedModelCode, modelCode, StringComparison.OrdinalIgnoreCase)
                && host.RenderedPartCount > 0
                && viewport is not null
                && !string.IsNullOrWhiteSpace(viewport.Backend)
                && !string.Equals(viewport.Backend, "pending", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(viewport.Backend, "unavailable", StringComparison.OrdinalIgnoreCase);
        }, TimeSpan.FromMinutes(5), "loaded preview " + modelCode, () =>
        {
            var host = Host(window);
            var browser = Browser(window);
            return "selected=" + (viewModel.SelectedAsset?.Record.Id ?? "null")
                + ";host=" + (host is not null) + ";code=" + (host?.SelectedModelCode ?? "")
                + ";browser=" + (browser is not null) + ";indexReady=" + (browser is not null && ReadBool(browser, "IndexReady"))
                + ";error=" + (browser is null ? "" : ReadString(browser, "LastError"));
        });
        return Host(window);
    }

    static async Task<int> RunAsync(string workspace, string outputFolder)
    {
        Directory.CreateDirectory(outputFolder);
        Environment.SetEnvironmentVariable("DQIX_AVALONIA_FLOW_DIAGNOSTICS", Path.Combine(outputFolder, "mainwindow-flow.log"));
        AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
        var preferencesPath = Path.Combine(outputFolder, "preferences.json");
        var preferencesService = new PreferencesService(preferencesPath);
        var preferences = preferencesService.Load();
        using var thumbnails = new WorkspaceThumbnailService(workspace);
        var location = WorkspaceDiscovery.Locate(workspace, null);
        if (!location.IsAvailable) throw new InvalidDataException("Workspace is unavailable: " + (location.Error ?? workspace));
        var options = AppLaunchOptions.Parse(new[]
        {
            "--workspace", workspace,
            "--category", "monsters",
            "--select", "monster:0001",
            "--tab", "Preview",
            "--preferences", preferencesPath
        });
        var viewModel = new MainWindowViewModel(
            new PreparedWorkspaceCatalogService(location.Root), thumbnails, preferencesService, preferences, location, options,
            newLocation => (new PreparedWorkspaceCatalogService(newLocation.Root), new WorkspaceThumbnailService(newLocation.Root)));
        var window = new MainWindow(viewModel)
        {
            Width = 900,
            Height = 850.0 / 1.5,
            Position = new PixelPoint(-6000, -6000),
            SystemDecorations = SystemDecorations.None
        };
        var exitCode = 0;
        Dispatcher.UIThread.Post(async () =>
        {
            try
            {
                window.Show();
                await WaitUntilAsync(() => viewModel.HasWorkspace && viewModel.BrowserItems.Count > 0 && viewModel.SelectedAsset is not null,
                    TimeSpan.FromMinutes(5), "monster list loaded", () => "items=" + viewModel.BrowserItems.Count + ";error=" + (viewModel.LoadError ?? "none"));
                if (!string.IsNullOrEmpty(viewModel.LoadError)) throw new InvalidDataException("Workspace load error: " + viewModel.LoadError);
                var oldHost = await WaitForLoadedPreviewAsync(window, viewModel, "z000a", null);
                var oldBrowser = Browser(window);
                var container = window.FindControl<Panel>("ModelWorkflowContainer") ?? throw new InvalidOperationException("ModelWorkflowContainer is missing.");
                var oldGpuViewport = Field(oldBrowser, "gpuViewport");
                Check(oldGpuViewport is not null && !ReadBool(oldBrowser, "IsDisposed"), "preview is open with a live renderer before the close");

                var files = viewModel.Tabs.FirstOrDefault(tab => tab.Kind == TabKind.Files)
                    ?? throw new InvalidOperationException("Files tab is missing.");
                viewModel.SelectTabCommand.Execute(files);
                await WaitUntilAsync(() => viewModel.ActiveTab?.Kind == TabKind.Files && !viewModel.ShowModelWorkspace && !container.IsVisible,
                    TimeSpan.FromSeconds(30), "preview closed with Files tab",
                    () => "tab=" + viewModel.ActiveTab?.Kind + ";show=" + viewModel.ShowModelWorkspace + ";container=" + container.IsVisible);
                await Task.Delay(150);
                Forms.Application.DoEvents();

                Check(Browser(window) is null && Host(window) is null, "closing the preview clears the window's model browser and preview host");
                Check(!container.Children.OfType<MonsterWorkflowNativeHost>().Any(), "closing the preview detaches the old host from the preview container");
                Check(ReadBool(oldBrowser, "IsDisposed") && Field(oldBrowser, "gpuViewport") is null, "closing the preview disposes the old browser renderer");
                Check(ReadBool(oldBrowser, "IsQuiescent"), "closing the preview leaves the old browser thumbnail and render workers quiescent");
                Check(ReadBool(oldHost, "_disposed"), "closing the preview unsubscribes the old host through DisposeWorkflow");

                var preview = viewModel.Tabs.FirstOrDefault(tab => tab.Kind == TabKind.Preview)
                    ?? throw new InvalidOperationException("Preview tab is missing.");
                viewModel.SelectTabCommand.Execute(preview);
                await WaitUntilAsync(() => viewModel.ActiveTab?.Kind == TabKind.Preview && viewModel.ShowModelWorkspace && container.IsVisible,
                    TimeSpan.FromSeconds(30), "preview tab reopened",
                    () => "tab=" + viewModel.ActiveTab?.Kind + ";show=" + viewModel.ShowModelWorkspace + ";container=" + container.IsVisible);
                var newHost = await WaitForLoadedPreviewAsync(window, viewModel, "z000a", oldHost);
                var newBrowser = Browser(window);
                Check(newHost is not null && !ReferenceEquals(newHost, oldHost), "reopening the preview creates a fresh host");
                Check(newBrowser is not null && !ReferenceEquals(newBrowser, oldBrowser) && !ReadBool(newBrowser, "IsDisposed"), "reopening the preview creates a fresh live browser renderer");
                Console.WriteLine("PREVIEW_CLOSE_TEARDOWN|checks=" + checks + ";result=PASS");
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error);
                exitCode = 1;
            }
            finally
            {
                try { window.Close(); } catch (Exception) { }
                Dispatcher.UIThread.ExitAllFrames();
            }
        });
        Dispatcher.UIThread.MainLoop(CancellationToken.None);
        return exitCode;
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length != 2)
        {
            Console.Error.WriteLine("Usage: <prepared-workspace> <output-folder>");
            return 2;
        }
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var workspace = Path.GetFullPath(args[0]);
        var outputFolder = Path.GetFullPath(args[1]);
        return RunAsync(workspace, outputFolder).GetAwaiter().GetResult();
    }
}
