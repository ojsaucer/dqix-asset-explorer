using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Media3D;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using DqixAvalonia;
using DqixAvalonia.Views;

if (args.Length != 3)
    throw new ArgumentException("Usage: DqixMapGpuSwapRegression <prepared-workspace> <source-root> <output-root>");

Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
var workspace = Path.GetFullPath(args[0]);
var sourceRoot = Path.GetFullPath(args[1]);
var outputRoot = Path.GetFullPath(args[2]);
Directory.CreateDirectory(outputRoot);
var options = new DqixModelOptions
{
    Workspace = workspace,
    CodeDirectory = sourceRoot,
    CacheDirectory = Path.Combine(workspace, "Staging", "agent2-map-gpu-swap", "cache")
};
foreach (var helper in new[] { "DqixAreaScenes.cs", "DqixModelResources.cs", "DqixModelGeometry.cs", "DqixModelRaster.cs" })
{
    var path = Directory.EnumerateFiles(Path.Combine(sourceRoot, "src", "DqixDesktop"), helper, SearchOption.AllDirectories).Where(path => !path.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar) && !path.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)).Single();
    options.HelperHashes.Add(helper, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))));
}

var view = new MapSceneAvaloniaView(options, DqixAreaScenes.MapFolder(workspace));
var stage = (Border)((Grid)view.Content!).Children[0];
var viewType = typeof(MapSceneAvaloniaView);
var cameraField = viewType.GetField("_camera", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
var minimumField = viewType.GetField("_minimumZoomDistance", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
var fitPointsField = viewType.GetField("_cameraFitPoints", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
var sceneField = viewType.GetField("_scene", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
var sceneIdentityField = viewType.GetField("_sceneCacheIdentity", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
var sceneCacheField = viewType.GetField("_sceneCache", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
var sceneCacheBytesField = viewType.GetField("_sceneCacheBytes", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
var loadOrGetSceneMethod = viewType.GetMethod("LoadOrGetCachedScene", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
var rememberSceneMethod = viewType.GetMethod("RememberScene", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
var gpuBackendField = typeof(DqixGpuViewport).GetField("backend", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
var renderMeshField = viewType.GetField("_renderMesh", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
var mapFitMethod = viewType.GetMethod("MapFitPoints", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
var frameFitMethod = viewType.GetMethod("FrameVisibleMapGeometry", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
var minDistanceMethod = viewType.GetMethod("MinimumMapCameraDistance", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
var schedulerType = viewType.GetNestedType("MapRenderTaskScheduler", System.Reflection.BindingFlags.NonPublic)
    ?? throw new InvalidOperationException("Map render scheduler type was not found.");
var scheduler = (TaskScheduler)(Activator.CreateInstance(schedulerType, nonPublic: true)
    ?? throw new InvalidOperationException("Could not create the map render scheduler."));
var schedulerLifetime = (IDisposable)scheduler;
var pointer = new Pointer(7, PointerType.Mouse, false);
var textureFrame = new DqixGpuViewport();
var renderMesh = (DqixModelMesh)renderMeshField.GetValue(view)!;
var records = new List<object>();
var totalFrames = 0;
var rendererDescription = "GPU/OpenGL (automatic backend selected)";
var renderThreads = new HashSet<int>();
var seenAreas = new HashSet<string>(StringComparer.Ordinal);

try
{
    foreach (var area in new[] { "F02", "S03", "B01M05", "S03", "F02" })
    {
        Console.WriteLine("LOAD " + area);
        var loadWatch = System.Diagnostics.Stopwatch.StartNew();
        var previousCache = (System.Collections.IDictionary)sceneCacheField.GetValue(view)!;
        var loadResult = ((DqixAreaScenes.Scene Scene, string Identity, bool CacheHit))loadOrGetSceneMethod.Invoke(view,
            new object[] { area, CancellationToken.None })!;
        var scene = loadResult.Scene;
        var cacheHit = loadResult.CacheHit;
        if (!seenAreas.Add(area) && !cacheHit)
            throw new InvalidOperationException($"Map scene cache missed on repeat selection: {area}");
        loadWatch.Stop();
        var previousScene = sceneField.GetValue(view) as DqixAreaScenes.Scene;
        if (previousScene is not null && !ReferenceEquals(previousScene, scene))
        {
            var previousIdentity = (string)sceneIdentityField.GetValue(view)!;
            if (!(bool)rememberSceneMethod.Invoke(view, new object[] { previousIdentity, previousScene })!)
                previousScene.Dispose();
        }
        sceneField.SetValue(view, scene);
        sceneIdentityField.SetValue(view, loadResult.Identity);
        Console.WriteLine("LOADED " + area);
        var evaluateWatch = System.Diagnostics.Stopwatch.StartNew();
        var parts = scene.EvaluateAt(Math.Max(0, scene.FirstVisibleTimeOfDay()), 0);
        evaluateWatch.Stop();
        var fitMesh = (DqixModelMesh)typeof(MapSceneAvaloniaView)
            .GetMethod("VisibleGeometryForFit", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(null, new object[] { parts })!;
        var fittedCamera = (DqixModelCamera)frameFitMethod.Invoke(null, new object[]
        {
            fitMesh, DqixModelThumbnailRecipe.CanonicalYaw, DqixModelThumbnailRecipe.CanonicalPitch, 1278, 684
        })!;
        var fitPoints = mapFitMethod.Invoke(null, new object[] { fitMesh })!;
        var minimum = (double)minDistanceMethod.Invoke(null, new object[] { fitPoints, fittedCamera })!;
        cameraField.SetValue(view, fittedCamera);
        fitPointsField.SetValue(view, fitPoints);
        minimumField.SetValue(view, minimum);
        renderMesh.ModelName = area;
        renderMesh.Parts.Clear();
        renderMesh.Parts.AddRange(parts);
        var raster = DqixAreaScenes.SceneRasterOptions(false);
        var startDistance = fittedCamera.Distance;
        var measures = new List<object>();
        var loadMs = loadWatch.Elapsed.TotalMilliseconds;
        var evaluateMs = evaluateWatch.Elapsed.TotalMilliseconds;

        void Capture(string label, int notchCount)
        {
            var camera = (DqixModelCamera)cameraField.GetValue(view)!;
            var frame = new DqixModelFrame(1278, 684, 28, 32, 42);
            var renderWatch = System.Diagnostics.Stopwatch.StartNew();
            var result = Task.Factory.StartNew(() =>
            {
                var ok = textureFrame.TryRenderStaticParts(renderMesh, camera, raster, part => scene.Texture(part), frame, out var triangles);
                return (ok, triangles, frame.HasVisibleGeometry, Environment.CurrentManagedThreadId, frame);
            }, CancellationToken.None, TaskCreationOptions.DenyChildAttach, scheduler).GetAwaiter().GetResult();
            renderWatch.Stop();
            if (!result.ok || !result.HasVisibleGeometry || result.triangles <= 0)
                throw new InvalidOperationException($"GPU map swap failed for {area}/{label}: ok={result.ok}; visible={result.HasVisibleGeometry}; triangles={result.triangles}; reason={textureFrame.FailureReason}");
            var backend = gpuBackendField.GetValue(textureFrame)
                ?? throw new InvalidOperationException("GPU backend was not retained after a successful map render.");
            var frameResultField = backend.GetType().GetField("reusableResult", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                ?? throw new InvalidOperationException("GPU frame result was not discoverable for draw profiling.");
            var frameResult = frameResultField.GetValue(backend)!;
            var drawCalls = (int)frameResult.GetType().GetField("DrawCalls")!.GetValue(frameResult)!;
            var partsDrawn = (int)frameResult.GetType().GetField("PartsDrawn")!.GetValue(frameResult)!;
            var partsCulled = (int)frameResult.GetType().GetField("PartsCulled")!.GetValue(frameResult)!;
            renderThreads.Add(result.Item4);
            var visiblePixels = 0;
            for (var i = 0; i < result.frame.Pixels.Length; i += 4)
                if (result.frame.Pixels[i] != 42 || result.frame.Pixels[i + 1] != 32 || result.frame.Pixels[i + 2] != 28) visiblePixels++;
            var pngWatch = System.Diagnostics.Stopwatch.StartNew();
            var png = Path.Combine(outputRoot, $"{area}-{label}.png");
            using (var bitmap = result.frame.ToBitmap()) bitmap.Save(png);
            pngWatch.Stop();
            var share = visiblePixels / (double)(result.frame.Width * result.frame.Height);
            measures.Add(new { label, notches = notchCount, cameraDistance = camera.Distance, minDistance = minimum,
                visiblePixels, visibleShare = share, triangles = result.triangles, renderThread = result.Item4, png,
                sceneLoadMs = label == "start" ? loadMs : 0.0, sceneEvaluationMs = label == "start" ? evaluateMs : 0.0,
                renderTotalMs = renderWatch.Elapsed.TotalMilliseconds, sceneBuildMs = textureFrame.LastSceneBuildMilliseconds,
                sceneUpdateMs = textureFrame.LastSceneUpdateMilliseconds, textureUploadMs = textureFrame.LastTextureUploadMilliseconds,
                geometryUploadMs = textureFrame.LastGeometryUploadMilliseconds, contextCreateMs = textureFrame.LastContextCreateMilliseconds,
                shaderCompileLinkMs = textureFrame.LastShaderCompileLinkMilliseconds, frameSetupMs = textureFrame.LastFrameSetupMilliseconds,
                drawMs = textureFrame.LastDrawMilliseconds, readbackMs = textureFrame.LastReadbackMilliseconds,
                readbackCopyMs = textureFrame.LastReadbackCopyMilliseconds, gpuPixelCopyMs = textureFrame.LastGpuPixelCopyMilliseconds,
                drawCalls, partsDrawn, partsCulled,
                bitmapPngMs = pngWatch.Elapsed.TotalMilliseconds });
            totalFrames++;
        }

        Capture("start", 0);
        for (var notch = 1; notch <= 2; notch++)
        {
            stage.RaiseEvent(new PointerWheelEventArgs(stage, pointer, stage, new Point(20, 20), (ulong)notch,
                new PointerPointProperties(), KeyModifiers.None, new Vector(0, 1)));
        }
        Capture("mid", 2);
        var closestNotches = 2;
        while (closestNotches < 12)
        {
            var before = ((DqixModelCamera)cameraField.GetValue(view)!).Distance;
            stage.RaiseEvent(new PointerWheelEventArgs(stage, pointer, stage, new Point(20, 20), (ulong)(closestNotches + 1),
                new PointerPointProperties(), KeyModifiers.None, new Vector(0, 1)));
            closestNotches++;
            var after = ((DqixModelCamera)cameraField.GetValue(view)!).Distance;
            if (after <= minimum + 1e-6 || Math.Abs(after - before) < 1e-9) break;
        }
        Capture("closest", closestNotches);
        var closest = ((DqixModelCamera)cameraField.GetValue(view)!).Distance;
        if (Math.Abs(closest - minimum) > 1e-5)
            throw new InvalidOperationException($"Avalonia wheel route did not reach the map zoom floor for {area}: {closest} vs {minimum}");
        var closestCamera = (DqixModelCamera)cameraField.GetValue(view)!;
        var eyeHeight = closestCamera.Center.Y + Math.Sin(closestCamera.Pitch) * closestCamera.Distance;
        var terrainHeight = ((System.Collections.IEnumerable)fitPoints).Cast<object>()
            .Select(point => (double)point.GetType().GetProperty("Y")!.GetValue(point)!).Max();
        if (eyeHeight < terrainHeight - 1e-5)
            throw new InvalidOperationException($"Closest map camera went below terrain for {area}: eye={eyeHeight}; terrain={terrainHeight}");
        records.Add(new { area, cacheHit, cacheLookupOrLoadMs = loadMs, retainedCacheEntries = previousCache.Count,
            retainedCacheBytes = (long)sceneCacheBytesField.GetValue(view)!, scenePartCount = parts.Count,
            materialCount = parts.Select(part => part.MaterialIndex).Distinct().Count(),
            texturedPartCount = parts.Count(part => !string.IsNullOrEmpty(part.TexturePath)),
            alphaPartCount = parts.Count(part => part.HasAlpha),
            worldUnits = new { x = scene.Bounds.SizeX, y = scene.Bounds.SizeY, z = scene.Bounds.SizeZ },
            radius = fittedCamera.Radius, startDistance, minimumDistance = minimum, closestDistance = closest,
            notchesToClosest = closestNotches, frames = measures });
        Console.WriteLine($"PASS real map GPU swap {area}: notches={closestNotches}; distance={closest:0.###}");
    }
}
finally
{
    Task.Factory.StartNew(textureFrame.Dispose, CancellationToken.None, TaskCreationOptions.DenyChildAttach, scheduler).GetAwaiter().GetResult();
    schedulerLifetime.Dispose();
    view.Dispose();
}

if (renderThreads.Count != 1)
    throw new InvalidOperationException($"GPU map swaps changed render-thread ownership: {string.Join(",", renderThreads)}");

var metricsPath = Path.Combine(outputRoot, "map-wheel-and-gpu-swap.json");
File.WriteAllText(metricsPath, System.Text.Json.JsonSerializer.Serialize(new
{
    viewportPixels = new { width = 1278, height = 684, logicalWidthAt150Percent = 852, logicalHeightAt150Percent = 456 },
    wheelEvent = "Avalonia PointerWheelEventArgs, normalized Delta.Y=1 per notch",
    distanceFloorFactor = 0.08,
    renderer = rendererDescription,
    totalFrames,
    maps = records
}, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"PASS repeated GPU map swap under load: {totalFrames} frames on persistent map render thread");
Console.WriteLine("METRICS " + metricsPath);
