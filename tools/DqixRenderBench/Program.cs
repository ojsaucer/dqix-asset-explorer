// Headless GPU offscreen render and frame-time probe for the OpenGL backend.
//
// Reads a neutral .dqixscene file (exported from the existing verified decoder by
// scripts/Measure-DqixRenderingBaseline.ps1), uploads it once, renders frames offscreen in a hidden
// WGL window, saves the last frame as PNG, and prints machine-readable measurements.
// Second slice: optional --poses <dqixposes> cycles exported bone matrices per frame (GPU skeletal
// skinning) and --cam-pos/--cam-target/--cam-fov/--cam-near/--cam-far pin the exact camera the
// software measurement renders with, so both PNGs can be compared pixel for pixel.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Numerics;
using Dqix.Rendering;
using Dqix.Rendering.OpenGL;

namespace Dqix.RenderBench
{
    public static class Program
    {
        const string PoseMagic = "DQIXPOS1";

        public static int Main(string[] args)
        {
            string scenePath = null, outPath = null, reportPath = null, backendText = null, posesPath = null;
            string camPosText = null, camTargetText = null;
            int width = 256, height = 192, frames = 120;
            float? camFov = null, camNear = null, camFar = null;
            bool fallbackTwoSided = false, fallbackIgnoreAlpha = false, fallbackTurnedYaw = false;
            double turnedYaw = 0.0;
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
                    case "--poses": posesPath = Next(); break;
                    case "--cam-pos": camPosText = Next(); break;
                    case "--cam-target": camTargetText = Next(); break;
                    case "--cam-fov": camFov = float.Parse(Next(), CultureInfo.InvariantCulture); break;
                    case "--cam-near": camNear = float.Parse(Next(), CultureInfo.InvariantCulture); break;
                    case "--cam-far": camFar = float.Parse(Next(), CultureInfo.InvariantCulture); break;
                    case "--fallback-two-sided": fallbackTwoSided = true; break;
                    case "--fallback-ignore-alpha": fallbackIgnoreAlpha = true; break;
                    case "--fallback-turned-yaw": fallbackTurnedYaw = true; break;
                    case "--turned-yaw": turnedYaw = double.Parse(Next(), CultureInfo.InvariantCulture); break;
                    case "--help": case "-h":
                        Console.WriteLine("DqixRenderBench --scene <file.dqixscene> --out <frame.png> [--width 256] [--height 192] [--frames 120] [--report report.json] [--backend opengl] [--poses file.dqixposes] [--cam-pos x,y,z --cam-target x,y,z --cam-fov 45 --cam-near 0.01 --cam-far 100] [--fallback-two-sided] [--fallback-ignore-alpha] [--fallback-turned-yaw] [--turned-yaw 0]");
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
            int skeletonJoints = scene.Skeleton == null ? 0 : scene.Skeleton.JointNames.Length;
            Matrix4x4[][] poses = null;
            RenderPose[] poseObjects = null;
            if (!String.IsNullOrWhiteSpace(posesPath))
            {
                int poseJoints;
                poses = LoadPoses(posesPath, skeletonJoints, out poseJoints);
                poseObjects = new RenderPose[poses.Length];
                for (int p = 0; p < poses.Length; p++)
                {
                    var pose = new RenderPose();
                    pose.ClipName = scene.Animations.Count > 0 ? (scene.Animations[0].Name ?? "") : "";
                    pose.Frame = p;
                    pose.TimeSeconds = p / 60.0;
                    pose.SkinMatrices = poses[p];
                    poseObjects[p] = pose;
                }
            }
            int skinnedParts = 0, skinnedVertices = 0;
            foreach (RenderPart part in scene.Parts)
            {
                if (part.SkinJointIndices != null && part.SkinJointIndices.Length > 0 && part.SkinVertices() > 0)
                {
                    skinnedParts++;
                    skinnedVertices += part.Vertices.Length;
                }
            }
            IRenderBackend backend = new OpenGLRenderBackend();
            try
            {
                backend.Initialize();
                string device = backend.DescribeDevice();
                RenderUploadStats upload = backend.UploadScene(scene);
                float aspect = width / (float)height;
                RenderCamera camera;
                if (!String.IsNullOrWhiteSpace(camPosText) || !String.IsNullOrWhiteSpace(camTargetText))
                {
                    if (String.IsNullOrWhiteSpace(camPosText) || String.IsNullOrWhiteSpace(camTargetText))
                        throw new ArgumentException("--cam-pos and --cam-target must be given together.");
                    camera = new RenderCamera();
                    camera.Position = ParseVector3(camPosText);
                    camera.Target = ParseVector3(camTargetText);
                    camera.Up = Vector3.UnitY;
                    camera.FieldOfViewYDegrees = camFov ?? 45f;
                    camera.Near = camNear ?? 0.01f;
                    camera.Far = camFar ?? 100f;
                    camera.Aspect = aspect;
                }
                else
                {
                    float fov = camFov ?? 45f;
                    // Same framing rule as DqixModelCamera.Fit for the model preview.
                    float distance = (float)(scene.BoundsRadius / Math.Sin(Math.Atan(Math.Tan(Math.PI / 8) * Math.Min(1, aspect))) * 1.1);
                    float near = camNear ?? Math.Max((float)1e-9, scene.BoundsRadius * 0.01f);
                    float far = camFar ?? Math.Max(near * 2f, scene.BoundsRadius * 100f);
                    camera = RenderCamera.FromOrbit(scene.BoundsCenter, scene.BoundsRadius, distance, 0.5f, 0.15f, fov, near, far, width, height);
                }
                var options = new RenderFrameOptions
                {
                    Width = width, Height = height,
                    FallbackTwoSidedWhenBlank = fallbackTwoSided,
                    FallbackIgnoreAlphaWhenBlank = fallbackIgnoreAlpha,
                    FallbackTurnedYawWhenBlank = fallbackTurnedYaw,
                    TurnedYaw = turnedYaw
                };
                RenderFrameResult frame = null;
                var frameMs = new List<double>(frames);
                long allocated = 0;
                var totalClock = Stopwatch.StartNew();
                for (int i = 0; i < frames; i++)
                {
                    RenderPose pose = poseObjects != null && poseObjects.Length > 0 ? poseObjects[i % poseObjects.Length] : null;
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    var watch = Stopwatch.StartNew();
                    frame = backend.RenderFrame(camera, options, pose);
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
                int dominantPoseFrame = poseObjects == null || poseObjects.Length == 0 ? -1 : (frames - 1) % poseObjects.Length;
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
                    ["skeletonJoints"] = skeletonJoints,
                    ["boneCount"] = ((OpenGLRenderBackend)backend).BoneCount,
                    ["skinnedParts"] = skinnedParts,
                    ["skinnedVertices"] = skinnedVertices,
                    ["poseFrames"] = poseObjects == null ? 0 : poseObjects.Length,
                    ["lastPoseFrame"] = dominantPoseFrame,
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
                    ["hasVisibleGeometry"] = frame.HasVisibleGeometry,
                    ["usedIgnoreAlphaFallback"] = frame.UsedIgnoreAlphaFallback,
                    ["usedNativeOpacityDisabledFallback"] = frame.UsedNativeOpacityDisabledFallback,
                    ["usedTwoSidedFallback"] = frame.UsedTwoSidedFallback,
                    ["usedTurnedYawFallback"] = frame.UsedTurnedYawFallback,
                    ["renderAttempts"] = frame.RenderAttempts,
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

        static Vector3 ParseVector3(string text)
        {
            string[] parts = text.Split(',');
            if (parts.Length != 3) throw new ArgumentException("Expected x,y,z but got: " + text);
            return new Vector3(
                float.Parse(parts[0], CultureInfo.InvariantCulture),
                float.Parse(parts[1], CultureInfo.InvariantCulture),
                float.Parse(parts[2], CultureInfo.InvariantCulture));
        }

        static Matrix4x4[][] LoadPoses(string path, int expectedJoints, out int joints)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var reader = new BinaryReader(stream, new UTF8Encoding(false)))
            {
                string magic = Encoding.ASCII.GetString(reader.ReadBytes(PoseMagic.Length));
                if (magic != PoseMagic) throw new InvalidDataException("Not a .dqixposes file.");
                int version = reader.ReadInt32();
                if (version != 1) throw new InvalidDataException("Unsupported .dqixposes version " + version + ".");
                int frames = reader.ReadInt32();
                joints = reader.ReadInt32();
                if (frames < 1) throw new InvalidDataException("Pose file has no frames.");
                if (expectedJoints <= 0) throw new InvalidDataException("Scene has no skeleton for a pose file.");
                if (joints != expectedJoints) throw new InvalidDataException("Pose joint count " + joints + " does not match scene skeleton " + expectedJoints + ".");
                var poses = new Matrix4x4[frames][];
                for (int f = 0; f < frames; f++)
                {
                    var matrices = new Matrix4x4[joints];
                    for (int j = 0; j < joints; j++)
                    {
                        Matrix4x4 m = new Matrix4x4();
                        m.M11 = reader.ReadSingle(); m.M12 = reader.ReadSingle(); m.M13 = reader.ReadSingle(); m.M14 = reader.ReadSingle();
                        m.M21 = reader.ReadSingle(); m.M22 = reader.ReadSingle(); m.M23 = reader.ReadSingle(); m.M24 = reader.ReadSingle();
                        m.M31 = reader.ReadSingle(); m.M32 = reader.ReadSingle(); m.M33 = reader.ReadSingle(); m.M34 = reader.ReadSingle();
                        m.M41 = reader.ReadSingle(); m.M42 = reader.ReadSingle(); m.M43 = reader.ReadSingle(); m.M44 = reader.ReadSingle();
                        matrices[j] = m;
                    }
                    poses[f] = matrices;
                }
                return poses;
            }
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

    static class RenderPartExtensions
    {
        public static int SkinVertices(this RenderPart part)
        {
            return part != null && part.Vertices != null ? part.Vertices.Length : 0;
        }
    }
}
