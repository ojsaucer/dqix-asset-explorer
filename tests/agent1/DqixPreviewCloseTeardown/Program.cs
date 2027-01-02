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

    static object ReadObject(object instance, string name) =>
        instance?.GetType().GetProperty(name, Flags)?.GetValue(instance)
            ?? instance?.GetType().GetField(name, Flags)?.GetValue(instance);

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

    static async Task<MonsterWorkflowNativeHost> WaitForLoadedPreviewAsync(MainWindow window, MainWindowViewModel viewModel, string modelCode, MonsterWorkflowNativeHost expectedHost, object expectedBrowser)
    {
        await WaitUntilAsync(() =>
        {
            var host = Host(window);
            var browser = Browser(window);
            var viewport = host is null ? null : Viewport(host);
            return host is not null
                && (expectedHost is null || ReferenceEquals(host, expectedHost))
                && browser is not null
                && (expectedBrowser is null || ReferenceEquals(browser, expectedBrowser))
                && !ReadBool(browser, "IsDisposed")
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
            var container = window.FindControl<Panel>("ModelWorkflowContainer");
            var hostStatus = container is null ? "" : string.Join(" | ", container.Children.OfType<TextBlock>().Select(block => block.Text));
            return "selected=" + (viewModel.SelectedAsset?.Record.Id ?? "null")
                + ";host=" + (host is not null) + ";code=" + (host?.SelectedModelCode ?? "")
                + ";browser=" + (browser is not null) + ";indexReady=" + (browser is not null && ReadBool(browser, "IndexReady"))
                + ";error=" + (browser is null ? "" : ReadString(browser, "LastError"))
                + ";hostStatus=" + hostStatus;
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
                var oldHost = await WaitForLoadedPreviewAsync(window, viewModel, "z000a", null, null);
                var oldBrowser = Browser(window);
                var container = window.FindControl<Panel>("ModelWorkflowContainer") ?? throw new InvalidOperationException("ModelWorkflowContainer is missing.");
                var oldViewport = Viewport(oldHost);
                var oldGpuViewport = Field(oldBrowser, "gpuViewport");
                Check(oldGpuViewport is not null && !ReadBool(oldBrowser, "IsDisposed") && !ReadBool(oldHost, "_disposed"), "preview is open with a live reusable browser and renderer");

                var files = viewModel.Tabs.FirstOrDefault(tab => tab.Kind == TabKind.Files)
                    ?? throw new InvalidOperationException("Files tab is missing.");
                var preview = viewModel.Tabs.FirstOrDefault(tab => tab.Kind == TabKind.Preview)
                    ?? throw new InvalidOperationException("Preview tab is missing.");
                for (var cycle = 1; cycle <= 5; cycle++)
                {
                    viewModel.SelectTabCommand.Execute(files);
                    await WaitUntilAsync(() => viewModel.ActiveTab?.Kind == TabKind.Files && !viewModel.ShowModelWorkspace && !container.IsVisible,
                        TimeSpan.FromSeconds(30), "preview closed with Files tab cycle " + cycle,
                        () => "tab=" + viewModel.ActiveTab?.Kind + ";show=" + viewModel.ShowModelWorkspace + ";container=" + container.IsVisible);
                    await Task.Delay(150);
                    Forms.Application.DoEvents();

                    Check(ReferenceEquals(Browser(window), oldBrowser) && ReferenceEquals(Host(window), oldHost),
                        "cycle " + cycle + ": closing keeps the same browser and host instances");
                    Check(ReferenceEquals(Field(oldHost, "_viewport"), oldViewport) && ReferenceEquals(Field(oldBrowser, "gpuViewport"), oldGpuViewport),
                        "cycle " + cycle + ": closing keeps the same renderer and viewport instances");
                    Check(container.Children.OfType<MonsterWorkflowNativeHost>().Contains(oldHost) && !ReadBool(oldBrowser, "IsDisposed") && !ReadBool(oldHost, "_disposed"),
                        "cycle " + cycle + ": closing keeps the host attached and does not dispose browser or host");
                    Console.WriteLine("CLOSE_STATE|cycle=" + cycle + ";quiescent=" + ReadBool(oldBrowser, "IsQuiescent")
                        + ";prewarm=" + ReadBool(oldBrowser, "PrewarmRunning")
                        + ";resultNull=" + (ReadObject(oldBrowser, "CurrentResult") is null)
                        + ";contextNull=" + (ReadObject(oldBrowser, "CurrentContext") is null)
                        + ";hostReset=" + ReadBool(window, "_modelPreviewClosed"));
                    Check(ReadBool(oldBrowser, "IsQuiescent") && !ReadBool(oldBrowser, "PrewarmRunning") && ReadObject(oldBrowser, "CurrentResult") is null && ReadObject(oldBrowser, "CurrentContext") is null,
                        "cycle " + cycle + ": closing leaves no running work and clears the loaded model");
                    Check(Field(oldViewport, "_frame") is null && Field(oldHost, "_pendingFrameClock") is null,
                        "cycle " + cycle + ": closing clears the render target and pending frame state");

                    viewModel.SelectTabCommand.Execute(preview);
                    await WaitUntilAsync(() => viewModel.ActiveTab?.Kind == TabKind.Preview && viewModel.ShowModelWorkspace && container.IsVisible,
                        TimeSpan.FromSeconds(30), "preview tab reopened cycle " + cycle,
                        () => "tab=" + viewModel.ActiveTab?.Kind + ";show=" + viewModel.ShowModelWorkspace + ";container=" + container.IsVisible);
                    await WaitForLoadedPreviewAsync(window, viewModel, "z000a", oldHost, oldBrowser);
                    Check(ReferenceEquals(Browser(window), oldBrowser) && ReferenceEquals(Host(window), oldHost) && ReferenceEquals(Field(oldHost, "_viewport"), oldViewport) && ReferenceEquals(Field(oldBrowser, "gpuViewport"), oldGpuViewport),
                        "cycle " + cycle + ": reopening reuses the same browser, host and renderer instances");
                }

                viewModel.SelectTabCommand.Execute(files);
                await WaitUntilAsync(() => viewModel.ActiveTab?.Kind == TabKind.Files && !viewModel.ShowModelWorkspace && !container.IsVisible,
                    TimeSpan.FromSeconds(30), "preview closed after five cycles",
                    () => "tab=" + viewModel.ActiveTab?.Kind + ";show=" + viewModel.ShowModelWorkspace + ";container=" + container.IsVisible);
                await Task.Delay(150);
                Forms.Application.DoEvents();
                Check(ReadBool(oldBrowser, "IsQuiescent") && ReadObject(oldBrowser, "CurrentResult") is null && ReferenceEquals(Browser(window), oldBrowser) && ReferenceEquals(Host(window), oldHost),
                    "after 5 open/close cycles the browser and renderer are the same instances with nothing running");

                window.Close();
                await Task.Delay(150);
                Forms.Application.DoEvents();
                Check(ReadBool(oldBrowser, "IsDisposed") && Field(oldBrowser, "gpuViewport") is null && ReadBool(oldBrowser, "IsQuiescent"),
                    "window close disposes the browser renderer and leaves it quiescent");
                Check(ReadBool(oldHost, "_disposed") && Browser(window) is null && Host(window) is null && !container.Children.OfType<MonsterWorkflowNativeHost>().Any(),
                    "window close unsubscribes the host and clears the preview references and container");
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
