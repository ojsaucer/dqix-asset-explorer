// Headless GPU offscreen render and frame-time probe for the OpenGL backend.
//
// Reads a neutral .dqixscene file (exported from the existing verified decoder by
// scripts/Measure-DqixRenderingBaseline.ps1), uploads it once, renders frames offscreen in a hidden
// WGL window, saves the last frame as PNG, and prints machine-readable measurements.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using Dqix.Rendering;
using Dqix.Rendering.OpenGL;

namespace Dqix.RenderBench
{
    public static class Program
    {
        public static int Main(string[] args)
        {
            string scenePath = null, outPath = null, reportPath = null, backendText = null;
            int width = 256, height = 192, frames = 120;
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                string Next() { if (i + 1 >= args.Length) throw new ArgumentException("Missing value after " + a); return args[++i]; }
                switch (a)
                {
                    case "--scene": scenePath = Next(); break;
                    case "--out": outPath = Next(); break;
                    case "--report": reportPath = Next(); break;
                    case "--width": width = int.Parse(Next(), CultureInfo.InvariantCulture); break;
                    case "--height": height = int.Parse(Next(), CultureInfo.InvariantCulture); break;
                    case "--frames": frames = int.Parse(Next(), CultureInfo.InvariantCulture); break;
                    case "--backend": backendText = Next(); break;
                    case "--help": case "-h":
                        Console.WriteLine("DqixRenderBench --scene <file.dqixscene> --out <frame.png> [--width 256] [--height 192] [--frames 120] [--report report.json]");
                        return 0;
                    default: throw new ArgumentException("Unknown argument: " + a);
                }
            }
            if (String.IsNullOrWhiteSpace(scenePath) || String.IsNullOrWhiteSpace(outPath))
            {
                Console.Error.WriteLine("Usage: DqixRenderBench --scene <file.dqixscene> --out <frame.png> [--width N] [--height N] [--frames N] [--report file]");
                return 2;
            }
            string backendSource;
            RenderBackendKind requested = RenderBackendSelector.Resolve(backendText, out backendSource);
            if (requested == RenderBackendKind.Software)
            {
                Console.Error.WriteLine("Software backend is the existing DqixModelRasterizer path; it is measured by scripts/Measure-DqixRenderingBaseline.ps1, not by this GPU probe.");
                return 3;
            }
            if (frames < 1) frames = 1;
            RenderScene scene = RenderSceneBinary.Read(scenePath);
            IRenderBackend backend = new OpenGLRenderBackend();
            try
            {
                backend.Initialize();
                string device = backend.DescribeDevice();
                RenderUploadStats upload = backend.UploadScene(scene);
                float aspect = width / (float)height;
                float fov = 45f;
                // Same framing rule as DqixModelCamera.Fit for the model preview.
                float distance = (float)(scene.BoundsRadius / Math.Sin(Math.Atan(Math.Tan(Math.PI / 8) * Math.Min(1, aspect))) * 1.1);
                float near = Math.Max((float)1e-9, scene.BoundsRadius * 0.01f);
                float far = Math.Max(near * 2f, scene.BoundsRadius * 100f);
                RenderCamera camera = RenderCamera.FromOrbit(scene.BoundsCenter, scene.BoundsRadius, distance, 0.5f, 0.15f, fov, near, far, width, height);
                var options = new RenderFrameOptions { Width = width, Height = height };
                RenderFrameResult frame = null;
                var frameMs = new List<double>(frames);
                long allocated = 0;
                var totalClock = Stopwatch.StartNew();
                for (int i = 0; i < frames; i++)
                {
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    var watch = Stopwatch.StartNew();
                    frame = backend.RenderFrame(camera, options);
                    watch.Stop();
                    allocated += GC.GetAllocatedBytesForCurrentThread() - before;
                    frameMs.Add(watch.Elapsed.TotalMilliseconds);
                }
                totalClock.Stop();
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath)));
                PngWriter.WriteRgba(outPath, frame.Width, frame.Height, frame.PixelsRgba);
                frameMs.Sort();
                double mean = 0; foreach (double ms in frameMs) mean += ms; mean /= frameMs.Count;
                double span = totalClock.Elapsed.TotalSeconds;
                double p50 = Percentile(frameMs, 0.50), p95 = Percentile(frameMs, 0.95), p99 = Percentile(frameMs, 0.99);
                long peak = Process.GetCurrentProcess().PeakWorkingSet64;
                var report = new Dictionary<string, object>
                {
                    ["backend"] = backend.Name,
                    ["backendRequested"] = requested.ToString(),
                    ["backendSelectionSource"] = backendSource,
                    ["device"] = device,
                    ["sceneId"] = scene.Id,
                    ["sceneName"] = scene.Name,
                    ["sceneSource"] = scene.Source,
                    ["sourceSha256"] = scene.SourceSha256,
                    ["sourceCommit"] = scene.SourceCommit,
                    ["width"] = width,
                    ["height"] = height,
                    ["partsUploaded"] = upload.Parts,
                    ["materialsUploaded"] = upload.Materials,
                    ["texturesUploaded"] = upload.Textures,
                    ["verticesUploaded"] = upload.Vertices,
                    ["trianglesUploaded"] = upload.Triangles,
                    ["vertexBufferBytes"] = upload.VertexBufferBytes,
                    ["indexBufferBytes"] = upload.IndexBufferBytes,
                    ["textureBytes"] = upload.TextureBytes,
                    ["uploadMs"] = Math.Round(upload.UploadMilliseconds, 3),
                    ["framesRendered"] = frames,
                    ["frameMeanMs"] = Math.Round(mean, 3),
                    ["frameP50Ms"] = Math.Round(p50, 3),
                    ["frameP95Ms"] = Math.Round(p95, 3),
                    ["frameP99Ms"] = Math.Round(p99, 3),
                    ["frameMaxMs"] = Math.Round(frameMs[frameMs.Count - 1], 3),
                    ["averageFps"] = Math.Round(frames / span, 2),
                    ["allocatedBytesPerFrame"] = (long)(allocated / frames),
                    ["drawCallsPerFrame"] = frame.DrawCalls,
                    ["partsDrawn"] = frame.PartsDrawn,
                    ["partsCulled"] = frame.PartsCulled,
                    ["partsHidden"] = frame.PartsHidden,
                    ["trianglesPerFrame"] = frame.Triangles,
                    ["peakWorkingSetMb"] = Math.Round(peak / (1024.0 * 1024.0), 1),
                    ["pngPath"] = Path.GetFullPath(outPath),
                    ["pngSha256"] = HashFile(outPath)
                };
                string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
                if (!String.IsNullOrWhiteSpace(reportPath)) File.WriteAllText(reportPath, json, new UTF8Encoding(false));
                Console.WriteLine(json);
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine("RENDER BENCH FAILED: " + error.Message);
                return 1;
            }
            finally { try { backend.Dispose(); } catch (Exception) { } }
        }

        static double Percentile(List<double> sorted, double fraction)
        {
            if (sorted.Count == 0) return 0;
            int index = (int)Math.Floor((sorted.Count - 1) * fraction);
            if (index < 0) index = 0;
            if (index >= sorted.Count) index = sorted.Count - 1;
            return sorted[index];
        }

        static string HashFile(string path)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
            using (var stream = File.OpenRead(path))
                return Convert.ToHexString(sha.ComputeHash(stream)).ToLowerInvariant();
        }
    }
}
