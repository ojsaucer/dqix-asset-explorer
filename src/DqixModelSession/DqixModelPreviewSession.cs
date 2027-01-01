using System;
using System.Collections.Generic;

namespace Dqix.ModelSession
{
    public struct DqixModelSessionVector3
    {
        public double X, Y, Z;
        public DqixModelSessionVector3(double x, double y, double z) { X = x; Y = y; Z = z; }
        public static DqixModelSessionVector3 operator +(DqixModelSessionVector3 a, DqixModelSessionVector3 b) { return new DqixModelSessionVector3(a.X + b.X, a.Y + b.Y, a.Z + b.Z); }
        public static DqixModelSessionVector3 operator -(DqixModelSessionVector3 a, DqixModelSessionVector3 b) { return new DqixModelSessionVector3(a.X - b.X, a.Y - b.Y, a.Z - b.Z); }
        public static DqixModelSessionVector3 operator *(DqixModelSessionVector3 a, double scale) { return new DqixModelSessionVector3(a.X * scale, a.Y * scale, a.Z * scale); }
    }

    public sealed class DqixModelSessionScene
    {
        public string ContextId { get; set; }
        public DqixModelSessionVector3 BoundsCenter { get; set; }
        public double BoundsRadius { get; set; }
        public int PartCount { get; set; }

        public DqixModelSessionScene() { ContextId = ""; }
    }

    public sealed class DqixModelSessionFrameOptions
    {
        public int Width { get; set; }
        public int Height { get; set; }
        public byte BackgroundR { get; set; }
        public byte BackgroundG { get; set; }
        public byte BackgroundB { get; set; }
        public bool DrawTextured { get; set; }
        public bool Lighting { get; set; }
        public bool Wireframe { get; set; }
        public bool HonorDoubleSided { get; set; }
        public bool AlphaBlending { get; set; }
        public float Ambient { get; set; }
        public float Fill { get; set; }
    }

    public enum DqixModelProjectionMode
    {
        Perspective = 0,
        Orthographic = 1
    }

    public enum DqixModelRenderDecision
    {
        WaitForIndex,
        WaitForModel,
        WaitForViewport,
        Idle,
        Render
    }

    public sealed class DqixModelLoadRequest
    {
        public string ContextId { get; private set; }
        public long Generation { get; private set; }

        internal DqixModelLoadRequest(string contextId, long generation)
        {
            ContextId = contextId ?? "";
            Generation = generation;
        }
    }

    // Numeric camera state shared by the WinForms adapter and Avalonia. Fit/reset equations match
    // the existing desktop preview camera; values use the rendering contract's vector types.
    public sealed class DqixModelSessionCamera
    {
        const double PitchLimit = 1.4;
        public DqixModelSessionVector3 Center { get; set; }
        public DqixModelSessionVector3 HomeCenter { get; private set; }
        public double Radius { get; set; }
        public double HomeRadius { get; private set; }
        public double Distance { get; set; }
        public double Yaw { get; set; }
        public double Pitch { get; set; }
        public double FieldOfView { get; set; }
        public double NearFactor { get; set; }
        public double FarFactor { get; set; }
        public double LastFitAspect { get; set; }
        public DqixModelProjectionMode ProjectionMode { get; set; }
        public double OrthographicSize { get; set; }

        public DqixModelSessionCamera()
        {
            Yaw = 0.5; Pitch = 0.15; FieldOfView = 45.0;
            NearFactor = 0.01; FarFactor = 100.0; LastFitAspect = double.NaN;
            ProjectionMode = DqixModelProjectionMode.Perspective; OrthographicSize = 2.0;
        }

        public DqixModelSessionVector3 Position
        {
            get
            {
                DqixModelSessionVector3 offset = Offset() * Distance;
                return Center + offset;
            }
        }

        DqixModelSessionVector3 Offset()
        {
            return new DqixModelSessionVector3(Math.Sin(Yaw) * Math.Cos(Pitch), Math.Sin(Pitch),
                Math.Cos(Yaw) * Math.Cos(Pitch));
        }

        public void SetHomeBounds(DqixModelSessionVector3 center, double radius)
        {
            HomeCenter = center;
            HomeRadius = radius;
            Center = center;
            Radius = radius;
        }

        public void Orbit(double horizontal, double vertical)
        {
            Yaw += horizontal;
            Pitch = Math.Max(-PitchLimit, Math.Min(PitchLimit, Pitch + vertical));
        }

        public void Fit(double aspect, bool restoreHome)
        {
            if (restoreHome && HomeRadius > 0) { Center = HomeCenter; Radius = HomeRadius; }
            if (Radius <= 0) return;
            if (!(aspect > 0) || Double.IsNaN(aspect) || Double.IsInfinity(aspect)) aspect = 1.0;
            Distance = FitDistance(aspect);
            LastFitAspect = aspect;
        }

        public double FitDistance(double aspect)
        {
            if (!(aspect > 0) || Double.IsNaN(aspect) || Double.IsInfinity(aspect)) aspect = 1.0;
            return Radius / Math.Sin(Math.Atan(Math.Tan(Math.PI / 8.0) * Math.Min(1.0, aspect))) * 1.1;
        }

        public void Reset(double aspect, double yaw)
        {
            if (HomeRadius > 0) { Center = HomeCenter; Radius = HomeRadius; }
            Yaw = yaw;
            Pitch = 0.15;
            Fit(aspect, false);
        }

        public void RefitForAspect(double aspect)
        {
            if (Radius <= 0) return;
            if (!(aspect > 0) || Double.IsNaN(aspect) || Double.IsInfinity(aspect)) return;
            if (!(LastFitAspect > 0)) { LastFitAspect = aspect; return; }
            if (Math.Abs(aspect - LastFitAspect) <= Math.Max(0.0001, LastFitAspect * 0.001)) return;
            double ratio = FitDistance(aspect) / FitDistance(LastFitAspect);
            if (ratio > 0 && !Double.IsNaN(ratio) && !Double.IsInfinity(ratio))
                Distance = ClampDistance(Distance * ratio, Radius);
            LastFitAspect = aspect;
        }

        public static double ClampDistance(double distance, double radius)
        {
            if (!(radius > 0) || Double.IsNaN(distance) || Double.IsInfinity(distance)) return distance;
            return Math.Max(radius * 0.02, Math.Min(radius * 20.0, distance));
        }

    }

    // Rendering options that have no WPF, WinForms, or drawing types. The adapter can layer its
    // model-specific overlays and alpha fallback details on top of this snapshot.
    public sealed class DqixModelSessionRasterOptions
    {
        public byte BackgroundR = 28, BackgroundG = 32, BackgroundB = 42;
        public bool DrawTextured = true;
        public bool Lighting;
        public bool Wireframe;
        public bool HonorDoubleSided;
        public bool AlphaBlending = true;
        public float Ambient = 0.58f;
        public float LightX = -1f, LightY = -2f, LightZ = -3f;
        public float FillX = 1f, FillY = 2f, FillZ = 3f;
        public float Fill = 0.25f;

        public DqixModelSessionFrameOptions CreateFrameOptions(int width, int height)
        {
            return new DqixModelSessionFrameOptions
            {
                Width = width,
                Height = height,
                BackgroundR = BackgroundR,
                BackgroundG = BackgroundG,
                BackgroundB = BackgroundB,
                DrawTextured = DrawTextured,
                Lighting = Lighting,
                Wireframe = Wireframe,
                HonorDoubleSided = HonorDoubleSided,
                AlphaBlending = AlphaBlending,
                Ambient = Ambient,
                Fill = Fill
            };
        }
    }

    // Shared, window-free model preview orchestration. UI hosts provide callbacks and choose how
    // to fulfill a request; this class only owns readiness, request generations, camera/settings,
    // and whether a render can be issued.
    public sealed class DqixModelPreviewSession
    {
        readonly List<Action> indexWaiters = new List<Action>();
        string pendingContextId = "";
        long generation;
        bool indexReady, indexFailed, modelReady, frameDirty = true;
        DqixModelSessionScene scene;

        public DqixModelSessionCamera Camera { get; private set; }
        public DqixModelSessionRasterOptions RasterOptions { get; private set; }
        public DqixModelProjectionMode ProjectionMode
        {
            get { return Camera.ProjectionMode; }
            set { Camera.ProjectionMode = value; Invalidate(); }
        }
        public double OrthographicSize
        {
            get { return Camera.OrthographicSize; }
            set { if (!(value > 0) || Double.IsNaN(value) || Double.IsInfinity(value)) throw new ArgumentOutOfRangeException("value"); Camera.OrthographicSize = value; Invalidate(); }
        }
        public bool IndexReady { get { return indexReady; } }
        public bool IndexFailed { get { return indexFailed; } }
        public string PendingContextId { get { return pendingContextId; } }
        public DqixModelSessionScene Scene { get { return scene; } }
        public long Generation { get { return generation; } }
        public event Action<DqixModelLoadRequest> ModelLoadRequested;

        public DqixModelPreviewSession()
        {
            Camera = new DqixModelSessionCamera();
            RasterOptions = new DqixModelSessionRasterOptions();
        }

        public void BeginIndexLoad()
        {
            indexReady = false;
            indexFailed = false;
        }

        public void WhenIndexReady(Action callback)
        {
            if (callback == null) throw new ArgumentNullException("callback");
            if (indexFailed) return;
            if (indexReady) { callback(); return; }
            indexWaiters.Add(callback);
        }

        public void CompleteIndexLoad(bool success)
        {
            indexReady = success;
            indexFailed = !success;
            long generationAtCompletion = generation;
            Action[] callbacks = indexWaiters.ToArray();
            indexWaiters.Clear();
            if (success)
                foreach (Action callback in callbacks) callback();
            if (success && pendingContextId.Length > 0 && generation == generationAtCompletion) EmitLoadRequest(pendingContextId);
        }

        public void Fit(DqixModelSessionVector3 center, double radius, double aspect)
        {
            Camera.SetHomeBounds(center, radius);
            Camera.Fit(aspect, true);
            Invalidate();
        }

        public void ResetCamera(double aspect, double yaw)
        {
            Camera.Reset(aspect, yaw);
            Invalidate();
        }

        public DqixModelLoadRequest RequestModel(string contextId)
        {
            if (String.IsNullOrWhiteSpace(contextId)) throw new ArgumentException("A verified model context id is required.", "contextId");
            pendingContextId = contextId;
            modelReady = false;
            Invalidate();
            if (!indexReady) return null;
            return EmitLoadRequest(contextId);
        }

        DqixModelLoadRequest EmitLoadRequest(string contextId)
        {
            generation++;
            var request = new DqixModelLoadRequest(contextId, generation);
            Action<DqixModelLoadRequest> handler = ModelLoadRequested;
            if (handler != null) handler(request);
            return request;
        }

        public void CompleteModelLoad(string contextId, long requestGeneration, bool success)
        {
            if (requestGeneration != generation || !String.Equals(contextId, pendingContextId, StringComparison.Ordinal)) return;
            modelReady = success;
            Invalidate();
        }

        public void CompleteModelLoad(string contextId, long requestGeneration, DqixModelSessionScene loadedScene)
        {
            if (requestGeneration != generation || !String.Equals(contextId, pendingContextId, StringComparison.Ordinal)) return;
            scene = loadedScene;
            modelReady = loadedScene != null;
            Invalidate();
        }

        public DqixModelRenderDecision DecideRender(bool viewportReady)
        {
            if (!indexReady) return DqixModelRenderDecision.WaitForIndex;
            if (!modelReady) return DqixModelRenderDecision.WaitForModel;
            if (!viewportReady) return DqixModelRenderDecision.WaitForViewport;
            return frameDirty ? DqixModelRenderDecision.Render : DqixModelRenderDecision.Idle;
        }

        public void Invalidate() { frameDirty = true; }
        public void MarkFrameRendered() { frameDirty = false; }
    }
}
