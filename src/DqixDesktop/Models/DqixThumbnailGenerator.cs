using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Media.Media3D;
using WpfPoint = System.Windows.Point;

// Phase 2 / Phase 6 thumbnail contracts and the single in-process thumbnail generator.
// The generator produces one canonical 256x256 master per master identity. The native path
// decodes NSBMD/NSBCA/NSBTA/NSBMA in process and rasterizes through DqixModelRasterizer; the
// proven converter path remains the fallback and records why it ran.
public enum DqixThumbnailGeneratorKind { None = 0, Native = 1, Converter = 2 }

public enum DqixThumbnailFallbackReason
{
    None = 0,
    NativeDisabled = 1,
    NativeUnsupportedFormat = 2,
    NativeParseFailed = 3,
    NativeVerificationFailed = 4,
    NativeNoVisibleGeometry = 5,
    NativeRenderFailed = 6,
    ConverterUnavailable = 7,
    ConverterFailed = 8,
    EmptyGeometry = 9,
    InvalidAsset = 10
}

public sealed class DqixThumbnailGenerateResult
{
    public bool Success;
    public bool Visible;
    public Bitmap Image;
    public DqixThumbnailGeneratorKind Generator = DqixThumbnailGeneratorKind.None;
    public string GeneratorVersion = "";
    public DqixThumbnailFallbackReason FallbackReason = DqixThumbnailFallbackReason.None;
    public string FallbackDetail = "";
    public DqixThumbnailResolvedPose ResolvedPose = new DqixThumbnailResolvedPose();
    public string FailureReason = "";
    public string FailureDetail = "";
    public double ElapsedMs;
    // Number of animation frame renders the pose rule attempted (diagnostic only).
    public int FrameEvaluations;
}

public interface IDqixThumbnailGenerator
{
    string Name { get; }
    string Version { get; }
    DqixThumbnailGenerateResult GenerateMaster(DqixThumbnailRequest request, CancellationToken token);
}

public sealed class DqixThumbnailGenerator : IDqixThumbnailGenerator, IDisposable
{
    public const string NativeThumbnailVersion = "dqix-native-thumb-1";
    const double SourceRate = 30.0;
    // Thumbnail frame sampling (Jay 2026-12-28): the original 0/50/80 positions keep their order.
    // Only when every existing check (including other-clip, ignore-alpha and rest fallbacks) is
    // blank are these nine positions tried in this order, stopping at the first visible frame.
    // At most 12 unique frame evaluations run per animation; a fallback position whose frame
    // index was already evaluated is skipped on short animations.
    static readonly double[] FallbackFractions = new double[] { 0.25, 0.65, 0.90, 0.125, 0.375, 0.575, 0.725, 0.85, 0.95 };
    readonly DqixModelResources resources;
    bool disposed;

    public DqixThumbnailGenerator(DqixModelResources resources)
    {
        if (resources == null) throw new ArgumentNullException("resources");
        this.resources = resources;
    }

    public string Name { get { return "native+wrapper"; } }
    public string Version { get { return NativeThumbnailVersion; } }
    // Diagnostic/measurement switch: skip the native path and record NativeDisabled.
    public bool DisableNative { get; set; }

    public void Dispose()
    {
        disposed = true;
    }

    public DqixThumbnailGenerateResult GenerateMaster(DqixThumbnailRequest request, CancellationToken token)
    {
        Stopwatch clock = Stopwatch.StartNew();
        var result = new DqixThumbnailGenerateResult();
        token.ThrowIfCancellationRequested();
        if (request == null || request.Context == null || request.Identity == null)
            return Fail(result, "InvalidAsset", "Missing request context or identity.", clock);
        DqixModelContext context = request.Context;
        DqixThumbnailIdentity master = request.Identity.ToMaster();
        if (!String.IsNullOrEmpty(context.IndexError))
            return Fail(result, "InvalidAsset", Bound("Model index entry is unavailable: " + context.IndexError), clock);
        if (String.IsNullOrEmpty(context.Id) || !IsHex64(context.SourceSHA256) || !IsHex64(context.NativeSHA256))
            return Fail(result, "InvalidAsset", "Model context has no exact id/source/native identity.", clock);
        if (!String.Equals(master.ContextId ?? "", context.Id, StringComparison.Ordinal) ||
            !String.Equals((master.SourceSha256 ?? "").ToLowerInvariant(), context.SourceSHA256.ToLowerInvariant(), StringComparison.Ordinal) ||
            !String.Equals((master.NativeSha256 ?? "").ToLowerInvariant(), context.NativeSHA256.ToLowerInvariant(), StringComparison.Ordinal))
            return Fail(result, "InvalidAsset", "Thumbnail identity does not match its model context.", clock);
        if (!String.IsNullOrEmpty(master.InventorySha256) &&
            !String.Equals(master.InventorySha256, (context.InventorySHA256 ?? "").ToLowerInvariant(), StringComparison.Ordinal))
            return Fail(result, "InvalidAsset", "Thumbnail identity inventory hash does not match its model context.", clock);

        DqixThumbnailFallbackReason nativeReason = DqixThumbnailFallbackReason.None;
        string nativeDetail = "";
        try
        {
            if (DisableNative)
                throw new NativeAbortException(DqixThumbnailFallbackReason.NativeDisabled, "Native path disabled by caller.");
            Bitmap nativeImage;
            bool nativeVisible;
            DqixThumbnailResolvedPose nativePose;
            int nativeEvaluations;
            if (TryNativeMaster(context, master, token, out nativeImage, out nativeVisible, out nativePose, out nativeReason, out nativeDetail, out nativeEvaluations))
            {
                result.Success = true;
                result.Visible = nativeVisible;
                result.Image = nativeImage;
                result.Generator = DqixThumbnailGeneratorKind.Native;
                result.GeneratorVersion = NativeThumbnailVersion;
                result.FallbackReason = DqixThumbnailFallbackReason.None;
                result.FallbackDetail = "";
                result.ResolvedPose = nativePose;
                result.FrameEvaluations = nativeEvaluations;
                result.ElapsedMs = clock.Elapsed.TotalMilliseconds;
                return result;
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception error)
        {
            nativeReason = error is InvalidDataException ? DqixThumbnailFallbackReason.NativeParseFailed : DqixThumbnailFallbackReason.NativeRenderFailed;
            nativeDetail = Bound(error.Message);
        }
        token.ThrowIfCancellationRequested();
        if (nativeReason == DqixThumbnailFallbackReason.None)
        {
            nativeReason = DqixThumbnailFallbackReason.NativeDisabled;
            nativeDetail = "Native generator did not run.";
        }

        try
        {
            Bitmap converted;
            bool convertedVisible;
            DqixThumbnailResolvedPose convertedPose;
            string converterFailure, converterDetail;
            int converterEvaluations;
            if (TryConverterMaster(context, master, token, out converted, out convertedVisible, out convertedPose, out converterFailure, out converterDetail, out converterEvaluations))
            {
                result.Success = true;
                result.Visible = convertedVisible;
                result.Image = converted;
                result.Generator = DqixThumbnailGeneratorKind.Converter;
                result.GeneratorVersion = DqixModelResources.ConverterSHA256;
                result.FallbackReason = nativeReason;
                result.FallbackDetail = Bound(nativeDetail);
                result.ResolvedPose = convertedPose;
                result.FrameEvaluations = converterEvaluations;
                result.ElapsedMs = clock.Elapsed.TotalMilliseconds;
                return result;
            }
            result.Success = false;
            result.FailureReason = converterFailure;
            result.FailureDetail = Bound(converterDetail);
            result.FallbackReason = nativeReason;
            result.FallbackDetail = Bound(nativeDetail);
            result.FrameEvaluations = converterEvaluations;
            result.ElapsedMs = clock.Elapsed.TotalMilliseconds;
            return result;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception error)
        {
            return Fail(result, IsConverterUnavailable(error.Message) ? "ConverterUnavailable" : "ConverterFailed",
                Bound(error.Message), clock, nativeReason, nativeDetail);
        }
    }

    static DqixThumbnailGenerateResult Fail(DqixThumbnailGenerateResult result, string failureReason,
        string detail, Stopwatch clock)
    {
        result.Success = false;
        result.Visible = false;
        result.Image = null;
        result.FailureReason = failureReason;
        result.FailureDetail = Bound(detail);
        result.ElapsedMs = clock.Elapsed.TotalMilliseconds;
        return result;
    }

    static DqixThumbnailGenerateResult Fail(DqixThumbnailGenerateResult result, string failureReason,
        string detail, Stopwatch clock, DqixThumbnailFallbackReason nativeReason, string nativeDetail)
    {
        result.Success = false;
        result.Visible = false;
        result.Image = null;
        result.FailureReason = failureReason;
        result.FailureDetail = Bound(detail);
        result.FallbackReason = nativeReason;
        result.FallbackDetail = Bound(nativeDetail);
        result.ElapsedMs = clock.Elapsed.TotalMilliseconds;
        return result;
    }

    static bool IsConverterUnavailable(string message)
    {
        string text = message ?? "";
        return text.IndexOf("Apicula converter is not", StringComparison.OrdinalIgnoreCase) >= 0 ||
            text.IndexOf("Apicula executable", StringComparison.OrdinalIgnoreCase) >= 0 ||
            text.IndexOf("Unsupported/changed Apicula", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    static bool IsHex64(string value)
    {
        if (value == null || value.Length != 64) return false;
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            bool ok = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
            if (!ok) return false;
        }
        return true;
    }

    static string Bound(string text)
    {
        if (String.IsNullOrEmpty(text)) return "";
        string clean = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return clean.Length <= 1024 ? clean : clean.Substring(0, 1024);
    }

    static DqixModelRasterOptions RasterOptions(DqixThumbnailRenderOptions options, bool ignoreAlpha)
    {
        options = options ?? DqixThumbnailRenderOptions.CanonicalMaster();
        return new DqixModelRasterOptions
        {
            Sampling = options.Sampling,
            TwoSided = options.TwoSided,
            HonorDoubleSided = options.HonorDoubleSided,
            DrawTextured = options.DrawTextured,
            Lighting = options.Lighting,
            Supersample = options.Supersample,
            BackgroundR = options.BackgroundR,
            BackgroundG = options.BackgroundG,
            BackgroundB = options.BackgroundB,
            FallbackTwoSidedWhenBlank = true,
            FallbackIgnoreAlphaWhenBlank = ignoreAlpha,
            FallbackTurnedYawWhenBlank = true,
            TurnedYaw = options.TurnedYaw
        };
    }

    static bool HasNonBackgroundPixel(Bitmap image, DqixThumbnailRenderOptions options)
    {
        if (image == null) return false;
        options = options ?? DqixThumbnailRenderOptions.CanonicalMaster();
        var area = new Rectangle(0, 0, image.Width, image.Height);
        BitmapData data = image.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            byte[] line = new byte[image.Width * 4];
            for (int y = 0; y < image.Height; y++)
            {
                Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), line, 0, line.Length);
                for (int x = 0; x < line.Length; x += 4)
                {
                    if (line[x + 3] != 0) return true;
                }
            }
            return false;
        }
        finally { image.UnlockBits(data); }
    }

    // The shared rasterizer stores transparent blends in premultiplied BGRA. Bitmap/PNG
    // consumers use straight-alpha ARGB, so normalize at this thumbnail boundary to avoid dark edges.
    static void MakeStraightAlpha(DqixModelFrame frame)
    {
        if (frame == null || !frame.TransparentOutput) return;
        byte[] pixels = frame.Pixels;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            int alpha = pixels[i + 3];
            if (alpha == 0) { pixels[i] = pixels[i + 1] = pixels[i + 2] = 0; continue; }
            if (alpha == 255) continue;
            pixels[i] = (byte)Math.Min(255, (pixels[i] * 255 + alpha / 2) / alpha);
            pixels[i + 1] = (byte)Math.Min(255, (pixels[i + 1] * 255 + alpha / 2) / alpha);
            pixels[i + 2] = (byte)Math.Min(255, (pixels[i + 2] * 255 + alpha / 2) / alpha);
        }
    }

    // ------------------------------------------------------------------------------------
    // Native path
    // ------------------------------------------------------------------------------------
    sealed class NativeAbortException : Exception
    {
        public readonly DqixThumbnailFallbackReason Reason;
        public NativeAbortException(DqixThumbnailFallbackReason reason, string message) : base(message) { Reason = reason; }
    }

    sealed class NativeClipData
    {
        public DqixNsbcaAnimation Animation;
        public DqixModelClip Synthetic;
        public int ClipIndex;
        public string Name { get { return Animation.Name ?? ""; } }
        public int Frames { get { return Animation.Frames; } }
    }

    bool TryNativeMaster(DqixModelContext context, DqixThumbnailIdentity master, CancellationToken token,
        out Bitmap image, out bool visible, out DqixThumbnailResolvedPose resolvedPose,
        out DqixThumbnailFallbackReason reason, out string detail, out int frameEvaluations)
    {
        image = null; visible = false; resolvedPose = new DqixThumbnailResolvedPose();
        reason = DqixThumbnailFallbackReason.None; detail = ""; frameEvaluations = 0;
        NativeInterpretation interpretation = null;
        try
        {
            token.ThrowIfCancellationRequested();
            if (context.PatternAnimations != null && context.PatternAnimations.Count > 0)
                throw new NativeAbortException(DqixThumbnailFallbackReason.NativeUnsupportedFormat,
                    "Pattern (BTP0/nsbtp) animation is not enabled on the native thumbnail path.");
            byte[] native;
            try { native = resources.VerifiedNativeBytes(context, token); }
            catch (OperationCanceledException) { throw; }
            catch (Exception error)
            {
                throw new NativeAbortException(DqixThumbnailFallbackReason.NativeVerificationFailed,
                    "Native model verification failed: " + error.Message);
            }
            DqixNsbmdModel model;
            try { model = DqixNsbmd.ReadGeometry(native, context.NativePath); }
            catch (OperationCanceledException) { throw; }
            catch (Exception error)
            {
                throw new NativeAbortException(DqixThumbnailFallbackReason.NativeParseFailed,
                    "Native NSBMD geometry decode failed: " + error.Message);
            }
            if (model == null || model.Shapes == null || model.Shapes.Count == 0 ||
                model.RenderDraws == null || model.RenderDraws.Count == 0)
                throw new NativeAbortException(DqixThumbnailFallbackReason.NativeNoVisibleGeometry,
                    "Native model has no render-script shape draws.");
            interpretation = NativeInterpretation.Build(resources, context, model, master, token);
            interpretation.AllowTurnedYaw = master.Pose == null || master.Pose.AllowTurnedYawFallback;
            DqixModelRasterOptions realOptions = RasterOptions(master.RenderOptions, false);
            DqixModelRasterOptions ignoreOptions = RasterOptions(master.RenderOptions, true);
            if (master.Pose != null && !master.Pose.AllowTurnedYawFallback)
            {
                realOptions.FallbackTurnedYawWhenBlank = false;
                ignoreOptions.FallbackTurnedYawWhenBlank = false;
            }
            DqixModelFrame frame;
            frame = RunPoseRule(interpretation, master.Pose ?? new DqixThumbnailPoseChoice(),
                realOptions, ignoreOptions, token, out resolvedPose, out frameEvaluations);
            if (frame == null || !frame.HasVisibleGeometry)
                throw new NativeAbortException(DqixThumbnailFallbackReason.NativeNoVisibleGeometry,
                    "Native pose rule produced no visible pixel.");
            MakeStraightAlpha(frame);
            image = DqixModelWindowsGeometry.ToBitmap(frame);
            visible = HasNonBackgroundPixel(image, master.RenderOptions);
            if (!visible)
            {
                image.Dispose(); image = null;
                throw new NativeAbortException(DqixThumbnailFallbackReason.NativeNoVisibleGeometry,
                    "Native render produced only background pixels.");
            }
            return true;
        }
        catch (OperationCanceledException) { if (image != null) { image.Dispose(); image = null; } throw; }
        catch (NativeAbortException abort)
        {
            if (image != null) { image.Dispose(); image = null; }
            reason = abort.Reason; detail = Bound(abort.Message);
            return false;
        }
        catch (Exception error)
        {
            if (image != null) { image.Dispose(); image = null; }
            reason = DqixThumbnailFallbackReason.NativeRenderFailed;
            detail = Bound(error.Message);
            return false;
        }
        finally
        {
            if (interpretation != null) interpretation.Dispose();
        }
    }

    static DqixNsbcaAnimation RestAnimation()
    {
        return new DqixNsbcaAnimation { Name = "rest", Frames = 1 };
    }

    sealed class NativeClipSet
    {
        public readonly List<DqixModelClip> Clips = new List<DqixModelClip>();
        public readonly List<DqixNsbcaAnimation> Animations = new List<DqixNsbcaAnimation>();
    }

    // The native mesh plus its verified bindings, decoded material tracks and lazy NSBCA clip reader.
    sealed class NativeInterpretation : ThumbnailPoseAdapter, IDisposable
    {
        const double Rate = 30.0;
        readonly DqixModelResources resources;
        readonly DqixModelContext context;
        readonly DqixNsbmdModel model;
        readonly DqixThumbnailIdentity master;
        readonly CancellationToken token;
        readonly List<DqixModelExportTexture> bindings = new List<DqixModelExportTexture>();
        readonly Dictionary<int, DqixModelTexture> textures = new Dictionary<int, DqixModelTexture>();
        readonly DqixModelMesh mesh = new DqixModelMesh();
        readonly List<System.Numerics.Vector3> restPoints = new List<System.Numerics.Vector3>();
        int[] globalShapeIndex;
        int[] globalLocalIndex;
        readonly Dictionary<int, int> shapeBase = new Dictionary<int, int>();
        readonly List<NativeClipData> clips = new List<NativeClipData>();
        int memberCursor;
        bool membersDone;
        public bool AllowTurnedYaw = true;

        NativeInterpretation(DqixModelResources resources, DqixModelContext context, DqixNsbmdModel model,
            DqixThumbnailIdentity master, CancellationToken token)
        {
            this.resources = resources; this.context = context; this.model = model;
            this.master = master; this.token = token;
        }

        public void Dispose()
        {
            foreach (DqixModelExportTexture binding in bindings)
                if (binding != null) binding.Dispose();
            bindings.Clear();
        }

        public static NativeInterpretation Build(DqixModelResources resources, DqixModelContext context,
            DqixNsbmdModel model, DqixThumbnailIdentity master, CancellationToken token)
        {
            var interp = new NativeInterpretation(resources, context, model, master, token);
            interp.BuildCore();
            return interp;
        }

        void BuildCore()
        {
            token.ThrowIfCancellationRequested();
            List<DqixModelExportTexture> resolved;
            try { resolved = resources.ResolveExportBindings(context, token); }
            catch (OperationCanceledException) { throw; }
            catch (Exception error)
            {
                throw new NativeAbortException(DqixThumbnailFallbackReason.NativeVerificationFailed,
                    "Native material binding verification failed: " + error.Message);
            }
            if (resolved != null) bindings.AddRange(resolved);
            int modelIndex = -1;
            foreach (DqixModelExportTexture candidate in bindings)
                if (candidate.Model == 0) { modelIndex = 0; break; }
            if (modelIndex < 0)
                foreach (DqixModelExportTexture candidate in bindings)
                    if (candidate.Model >= 0) { modelIndex = candidate.Model; break; }
            if (modelIndex < 0)
                throw new NativeAbortException(DqixThumbnailFallbackReason.NativeVerificationFailed,
                    "No verified native model/material context is available.");
            var bindingByMaterial = new Dictionary<int, DqixModelExportTexture>();
            foreach (DqixModelExportTexture candidate in bindings)
            {
                if (candidate.Model != modelIndex || candidate.Material < 0) continue;
                if (bindingByMaterial.ContainsKey(candidate.Material))
                    throw new NativeAbortException(DqixThumbnailFallbackReason.NativeVerificationFailed,
                        "Duplicate native material binding for material " + candidate.Material + ".");
                bindingByMaterial[candidate.Material] = candidate;
            }
            var materialByIndex = new Dictionary<int, DqixNsbmdMaterial>();
            foreach (DqixNsbmdMaterial material in model.Materials)
            {
                if (material == null) continue;
                if (materialByIndex.ContainsKey(material.Index))
                    throw new NativeAbortException(DqixThumbnailFallbackReason.NativeParseFailed,
                        "Duplicate native material index " + material.Index + ".");
                materialByIndex[material.Index] = material;
            }
            var shapeByIndex = new Dictionary<int, DqixNsbmdShape>();
            foreach (DqixNsbmdShape shape in model.Shapes)
            {
                if (shape == null) continue;
                if (shapeByIndex.ContainsKey(shape.Index))
                    throw new NativeAbortException(DqixThumbnailFallbackReason.NativeParseFailed,
                        "Duplicate native shape index " + shape.Index + ".");
                shapeByIndex[shape.Index] = shape;
            }
            var referenced = new SortedSet<int>();
            foreach (DqixNsbmdDraw draw in model.RenderDraws)
            {
                if (draw == null) throw new NativeAbortException(DqixThumbnailFallbackReason.NativeParseFailed, "Null native render draw.");
                DqixNsbmdShape shape;
                if (!shapeByIndex.TryGetValue(draw.ShapeIndex, out shape))
                    throw new NativeAbortException(DqixThumbnailFallbackReason.NativeParseFailed,
                        "Render draw references missing shape " + draw.ShapeIndex + ".");
                DqixNsbmdMaterial material;
                if (!materialByIndex.TryGetValue(draw.MaterialIndex, out material))
                    throw new NativeAbortException(DqixThumbnailFallbackReason.NativeParseFailed,
                        "Render draw references missing material " + draw.MaterialIndex + ".");
                DqixModelExportTexture binding;
                if (!bindingByMaterial.TryGetValue(draw.MaterialIndex, out binding) || binding == null)
                    throw new NativeAbortException(DqixThumbnailFallbackReason.NativeVerificationFailed,
                        "Material " + draw.MaterialIndex + " has no verified native binding.");
                if (binding.Address == null)
                    throw new NativeAbortException(DqixThumbnailFallbackReason.NativeVerificationFailed,
                        "Material " + draw.MaterialIndex + " has no verified native addressing.");
                if (!binding.FlatColor && (!binding.Textured || binding.Pixels == null || binding.Width <= 0 || binding.Height <= 0))
                    throw new NativeAbortException(DqixThumbnailFallbackReason.NativeVerificationFailed,
                        "Material " + draw.MaterialIndex + " has no verified texture or flat colour.");
                if (!binding.FlatColor && shape.Texcoords.Count != shape.Positions.Count)
                    throw new NativeAbortException(DqixThumbnailFallbackReason.NativeVerificationFailed,
                        "Textured shape " + shape.Index + " has no native texture coordinates.");
                if (shape.Positions.Count == 0 || shape.Triangles.Count == 0 || shape.Triangles.Count % 3 != 0)
                    throw new NativeAbortException(DqixThumbnailFallbackReason.NativeParseFailed,
                        "Shape " + shape.Index + " has invalid triangle geometry.");
                referenced.Add(shape.Index);
            }
            if (referenced.Count == 0)
                throw new NativeAbortException(DqixThumbnailFallbackReason.NativeNoVisibleGeometry,
                    "Native model references no shape geometry.");
            bool anyTextured = false;
            foreach (DqixNsbmdDraw draw in model.RenderDraws)
            {
                DqixModelExportTexture binding;
                if (bindingByMaterial.TryGetValue(draw.MaterialIndex, out binding) && binding != null && !binding.FlatColor)
                { anyTextured = true; break; }
            }
            // Rest geometry: skinned shapes use the preview pose expression; unskinned shapes keep
            // their stored positions (the preview ShapeMatrix identity fallback).
            DqixModelPose restPose = null;
            if (model.Nodes.Count > 0)
            {
                try { restPose = DqixModelPoseBuilder.Build(model, RestAnimation(), 0); }
                catch (OperationCanceledException) { throw; }
                catch (Exception error)
                {
                    throw new NativeAbortException(DqixThumbnailFallbackReason.NativeParseFailed,
                        "Native rest pose evaluation failed: " + error.Message);
                }
            }
            var restByShape = new Dictionary<int, List<float[]>>();
            if (restPose != null) foreach (DqixModelPoseShape shape in restPose.Shapes) restByShape[shape.ShapeIndex] = shape.Positions;
            var restPositionByVertex = new List<float[]>();
            var uvByVertex = new List<WpfPoint>();
            var gShape = new List<int>();
            var gLocal = new List<int>();
            foreach (int shapeIndex in referenced)
            {
                DqixNsbmdShape shape = shapeByIndex[shapeIndex];
                shapeBase[shapeIndex] = restPositionByVertex.Count;
                List<float[]> posed;
                if (!restByShape.TryGetValue(shapeIndex, out posed) || posed == null || posed.Count != shape.Positions.Count)
                    posed = shape.Positions;
                DqixModelExportTexture binding;
                bindingByMaterial.TryGetValue(shape.MaterialIndex, out binding);
                int texWidth = binding != null && binding.Width > 0 ? binding.Width : 0;
                int texHeight = binding != null && binding.Height > 0 ? binding.Height : 0;
                bool texturedShape = binding != null && !binding.FlatColor && texWidth > 0 && texHeight > 0;
                for (int v = 0; v < shape.Positions.Count; v++)
                {
                    restPositionByVertex.Add(posed[v]);
                    gShape.Add(shapeIndex); gLocal.Add(v);
                    WpfPoint uv = new WpfPoint(0, 0);
                    if (texturedShape && v < shape.Texcoords.Count && shape.Texcoords[v] != null && shape.Texcoords[v].Length >= 2)
                        uv = new WpfPoint(shape.Texcoords[v][0] / (double)texWidth, shape.Texcoords[v][1] / (double)texHeight);
                    uvByVertex.Add(uv);
                }
            }
            globalShapeIndex = gShape.ToArray();
            globalLocalIndex = gLocal.ToArray();
            int totalVertices = restPositionByVertex.Count;
            if (totalVertices == 0)
                throw new NativeAbortException(DqixThumbnailFallbackReason.NativeNoVisibleGeometry,
                    "Native model produced no vertices.");
            // Partition the render draws by (material, node visibility), first-occurrence order.
            var groups = new List<PartGroup>();
            var groupLookup = new Dictionary<string, PartGroup>(StringComparer.Ordinal);
            foreach (DqixNsbmdDraw draw in model.RenderDraws)
            {
                string key = draw.MaterialIndex.ToString(CultureInfo.InvariantCulture) + "|" + (draw.Visible ? "1" : "0");
                PartGroup group;
                if (!groupLookup.TryGetValue(key, out group))
                {
                    group = new PartGroup { MaterialIndex = draw.MaterialIndex, Hidden = !draw.Visible };
                    groupLookup[key] = group; groups.Add(group);
                }
                group.Draws.Add(draw);
            }
            mesh.ModelName = model.ModelName;
            mesh.Vertices = totalVertices;
            foreach (PartGroup group in groups)
            {
                token.ThrowIfCancellationRequested();
                DqixNsbmdMaterial material = materialByIndex[group.MaterialIndex];
                DqixModelExportTexture binding = bindingByMaterial[group.MaterialIndex];
                var part = new DqixModelPart();
                part.MaterialIndex = group.MaterialIndex;
                part.ModelIndex = modelIndex;
                part.ModelName = String.IsNullOrEmpty(binding.Address.ConverterModelName) ? model.ModelName : binding.Address.ConverterModelName;
                part.MaterialName = String.IsNullOrEmpty(binding.Address.ConverterMaterialName) ? material.Name : binding.Address.ConverterMaterialName;
                part.HiddenByNodeVisibility = group.Hidden;
                part.MaterialTextureName = binding.TextureName;
                part.Address = binding.Address;
                part.AssetId = binding.AssetId;
                part.HasAlpha = binding.Alpha;
                part.NativeAlpha = binding.NativeAlpha;
                part.BaseNativeAlpha = binding.NativeAlpha;
                part.DoubleSided = binding.DoubleSided;
                if (binding.FlatColor)
                {
                    part.HasFlatColor = true;
                    part.FlatR = binding.FlatR; part.FlatG = binding.FlatG; part.FlatB = binding.FlatB;
                    part.Reason = binding.Reason ?? "";
                    part.Disposition = "native flat material colour (no texture)";
                }
                else
                {
                    part.Reason = "";
                    part.Disposition = "native in-process texture binding";
                    part.TexturePath = "native-thumbnail:" + (binding.TextureName ?? "");
                    if (anyTextured)
                    {
                        for (int v = 0; v < totalVertices; v++) part.UV.Add(DqixModelWindowsGeometry.ToVector2(uvByVertex[v]));
                    }
                }
                for (int v = 0; v < totalVertices; v++)
                {
                    float[] position = restPositionByVertex[v];
                    System.Numerics.Vector3 p = new System.Numerics.Vector3(position[0], position[1], position[2]);
                    part.Positions.Add(p);
                    if (restPoints.Count < totalVertices) restPoints.Add(p);
                }
                foreach (DqixNsbmdDraw draw in group.Draws)
                {
                    DqixNsbmdShape shape = shapeByIndex[draw.ShapeIndex];
                    int b = shapeBase[draw.ShapeIndex];
                    for (int t = 0; t + 2 < shape.Triangles.Count; t += 3)
                    {
                        int i0 = shape.Triangles[t], i1 = shape.Triangles[t + 1], i2 = shape.Triangles[t + 2];
                        if (i0 < 0 || i1 < 0 || i2 < 0 || i0 >= shape.Positions.Count || i1 >= shape.Positions.Count || i2 >= shape.Positions.Count)
                            throw new NativeAbortException(DqixThumbnailFallbackReason.NativeParseFailed,
                                "Shape " + shape.Index + " triangle index is out of bounds.");
                        part.Indices.Add(b + i0); part.Indices.Add(b + i1); part.Indices.Add(b + i2);
                    }
                }
                mesh.Parts.Add(part);
                mesh.Polygons += part.Indices.Count / 3;
            }
            if (mesh.Parts.Count == 0 || mesh.Parts.Sum(p => (long)p.Indices.Count) == 0)
                throw new NativeAbortException(DqixThumbnailFallbackReason.NativeNoVisibleGeometry,
                    "Native model produced no drawable triangles.");
            // Native texture sampling per part, in converter part order. Each part transforms its
            // own UVs/atlas exactly like the converter loader; the material texture dictionary keeps
            // the last processed atlas (the converter writes the same material path the same way).
            foreach (DqixModelPart part in mesh.Parts)
            {
                token.ThrowIfCancellationRequested();
                if (part.HasFlatColor) continue;
                DqixModelExportTexture binding = bindingByMaterial[part.MaterialIndex];
                try
                {
                    int atlasWidth, atlasHeight;
                    bool nativeSampling;
                    using (Bitmap atlas = DqixModelResources.PreviewTextureSampling(part, binding.Pixels, binding.Address,
                        token, true, out atlasWidth, out atlasHeight, out nativeSampling))
                    {
                        DqixModelTexture texture = DqixModelWindowsGeometry.LoadTextureFromBitmap(nativeSampling ? binding.Pixels : atlas);
                        DqixModelWindowsGeometry.ApplyAddressing(texture, part);
                        textures[part.MaterialIndex] = texture;
                    }
                }
                catch (OperationCanceledException) { throw; }
                catch (InvalidDataException error)
                {
                    throw new NativeAbortException(DqixThumbnailFallbackReason.NativeVerificationFailed,
                        "Native texture sampling refused for material " + part.MaterialIndex + ": " + error.Message);
                }
            }
            // Native material (BTA0) and colour (BMA0) animation tracks from the verified members.
            LoadMaterialTracks();
            // Add material tracks to the mesh now that all parts exist.
            foreach (DqixModelMaterialTrack track in loadedTracks) mesh.MaterialTracks.Add(track);
        }

        sealed class PartGroup
        {
            public int MaterialIndex;
            public bool Hidden;
            public readonly List<DqixNsbmdDraw> Draws = new List<DqixNsbmdDraw>();
        }

        readonly List<DqixModelMaterialTrack> loadedTracks = new List<DqixModelMaterialTrack>();
        void LoadMaterialTracks()
        {
            loadedTracks.Clear();
            if (context.MaterialAnimations != null)
            {
                foreach (DqixAnimationMember member in context.MaterialAnimations)
                {
                    token.ThrowIfCancellationRequested();
                    byte[] bytes;
                    try { bytes = resources.VerifiedAnimationMemberBytes(member, token); }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception error)
                    {
                        throw new NativeAbortException(DqixThumbnailFallbackReason.NativeVerificationFailed,
                            "Native material animation member verification failed: " + error.Message);
                    }
                    try
                    {
                        foreach (var track in DqixAreaScenes.ReadMaterialTracks(bytes, true))
                            loadedTracks.Add(new DqixModelMaterialTrack { Material = track.Material, Frames = track.Frames, Channels = track.Channels, UV = track.UV });
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception error)
                    {
                        throw new NativeAbortException(DqixThumbnailFallbackReason.NativeParseFailed,
                            "Native material animation decode failed: " + error.Message);
                    }
                }
            }
            if (context.ColourAnimations != null)
            {
                foreach (DqixAnimationMember member in context.ColourAnimations)
                {
                    token.ThrowIfCancellationRequested();
                    byte[] bytes;
                    try { bytes = resources.VerifiedAnimationMemberBytes(member, token); }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception error)
                    {
                        throw new NativeAbortException(DqixThumbnailFallbackReason.NativeVerificationFailed,
                            "Native colour animation member verification failed: " + error.Message);
                    }
                    try
                    {
                        foreach (var track in DqixAreaScenes.ReadMaterialTracks(bytes, false))
                            loadedTracks.Add(new DqixModelMaterialTrack { Material = track.Material, Frames = track.Frames, Channels = track.Channels, UV = track.UV });
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception error)
                    {
                        throw new NativeAbortException(DqixThumbnailFallbackReason.NativeParseFailed,
                            "Native colour animation decode failed: " + error.Message);
                    }
                }
            }
        }

        // ---- clip metadata (lazy: decode member members only as needed) ----
        DqixNsbcaAnimation[] DecodeMember(int memberIndex)
        {
            DqixAnimationMember member = context.Animations[memberIndex];
            byte[] bytes;
            try { bytes = resources.VerifiedAnimationMemberBytes(member, token); }
            catch (OperationCanceledException) { throw; }
            catch (Exception error)
            {
                throw new NativeAbortException(DqixThumbnailFallbackReason.NativeVerificationFailed,
                    "Native animation member verification failed: " + error.Message);
            }
            try { return DqixNsbca.Read(bytes, context.NativePath).ToArray(); }
            catch (OperationCanceledException) { throw; }
            catch (Exception error)
            {
                throw new NativeAbortException(DqixThumbnailFallbackReason.NativeParseFailed,
                    "Native NSBCA decode failed: " + error.Message);
            }
        }

        void ScanMember(int memberIndex)
        {
            DqixNsbcaAnimation[] animations = DecodeMember(memberIndex);
            foreach (DqixNsbcaAnimation animation in animations)
            {
                if (animation == null || animation.Frames <= 1 || animation.ConverterRejected) continue;
                var clip = new DqixModelClip { Name = animation.Name, Duration = (animation.Frames - 1) / Rate };
                double[] times = new double[animation.Frames];
                for (int i = 0; i < times.Length; i++) times[i] = i / Rate;
                clip.Tracks.Add(new DqixModelJointTrack { Joint = 0, Times = times, Frames = new System.Numerics.Matrix4x4[0] });
                var data = new NativeClipData { Animation = animation, Synthetic = clip, ClipIndex = clips.Count };
                clips.Add(data); mesh.Clips.Add(clip);
            }
        }

        bool ScanNextMember()
        {
            if (membersDone) return false;
            if (context.Animations == null || memberCursor >= context.Animations.Count) { membersDone = true; return false; }
            ScanMember(memberCursor++);
            if (memberCursor >= context.Animations.Count) membersDone = true;
            return true;
        }

        void EnsureScannedTo(int clipIndex)
        {
            while (clips.Count <= clipIndex && ScanNextMember()) { }
        }

        int EnsureClipCount()
        {
            while (ScanNextMember()) { }
            return clips.Count;
        }

        NativeClipData GetClip(int clipIndex)
        {
            EnsureScannedTo(clipIndex);
            if (clipIndex < 0 || clipIndex >= clips.Count)
                throw new NativeAbortException(DqixThumbnailFallbackReason.NativeParseFailed,
                    "Native clip index " + clipIndex + " is unavailable.");
            return clips[clipIndex];
        }

        public override int FindStandOrFirst(out string clipRule)
        {
            clipRule = "none";
            EnsureClipCount();
            for (int i = 0; i < clips.Count; i++)
                if (String.Equals(clips[i].Name, "stand", StringComparison.Ordinal))
                { clipRule = "exact-stand"; return i; }
            if (master.Pose != null && String.Equals(master.Pose.ClipPolicy, "stand-else-idle", StringComparison.Ordinal))
            {
                for (int i = 0; i < clips.Count; i++)
                    if (String.Equals(clips[i].Name, "idle", StringComparison.Ordinal))
                    { clipRule = "exact-idle"; return i; }
                return -1;
            }
            if (clips.Count > 0) { clipRule = "first-clip"; return 0; }
            return -1;
        }

        public override int FindExplicitClip(string clipName, int clipIndex)
        {
            if (!String.IsNullOrEmpty(clipName))
            {
                while (true)
                {
                    EnsureScannedTo(clips.Count);
                    for (int i = 0; i < clips.Count; i++)
                        if (String.Equals(clips[i].Name, clipName, StringComparison.Ordinal)) return i;
                    if (membersDone) return -1;
                    ScanNextMember();
                }
            }
            if (clipIndex >= 0)
            {
                EnsureScannedTo(clipIndex);
                return clipIndex < clips.Count ? clipIndex : -1;
            }
            return -1;
        }

        public override int EnsureClipCountForFallback()
        {
            return EnsureClipCount();
        }

        public override string ClipNameAt(int index)
        {
            return GetClip(index).Name;
        }

        public override bool HasMaterialAnimation
        {
            get { return mesh.MaterialTracks != null && mesh.MaterialTracks.Count > 0; }
        }

        public override double ClipFractionTime(int clipIndex, double fraction)
        {
            NativeClipData clip = GetClip(clipIndex);
            int frames = DqixModelSkin.Frames(clip.Synthetic);
            double rate = DqixModelSkin.SampleRate(clip.Synthetic);
            double last = frames > 1 && rate > 0 ? (frames - 1) / rate : Math.Max(0, clip.Synthetic.Duration);
            if (double.IsNaN(fraction) || double.IsInfinity(fraction) || fraction <= 0) return 0;
            if (fraction > 1) fraction = 1;
            return Math.Max(0, last * fraction);
        }

        public override int ClipMaterialFrame(int clipIndex, double seconds)
        {
            return DqixModelSkin.ClipMaterialFrame(GetClip(clipIndex).Synthetic, seconds);
        }

        public override int MaterialFrameAtFraction(double fraction)
        {
            return DqixModelSkin.MaterialFrameAtFraction(mesh, fraction);
        }

        void ApplyPositions(DqixModelPose pose)
        {
            Dictionary<int, List<float[]>> posedByShape = null;
            if (pose != null)
            {
                posedByShape = new Dictionary<int, List<float[]>>();
                foreach (DqixModelPoseShape shape in pose.Shapes) posedByShape[shape.ShapeIndex] = shape.Positions;
            }
            int count = restPoints.Count;
            var points = new List<System.Numerics.Vector3>(count);
            for (int v = 0; v < count; v++)
            {
                List<float[]> posed = null;
                float[] position = null;
                if (posedByShape != null && posedByShape.TryGetValue(globalShapeIndex[v], out posed) &&
                    posed != null && globalLocalIndex[v] < posed.Count)
                    position = posed[globalLocalIndex[v]];
                if (position == null) { points.Add(restPoints[v]); continue; }
                points.Add(new System.Numerics.Vector3(position[0], position[1], position[2]));
            }
            foreach (DqixModelPart part in mesh.Parts)
                for (int v = 0; v < count; v++) part.Positions[v] = points[v];
        }

        public override void ApplyClipFrame(int clipIndex, double seconds)
        {
            NativeClipData clip = GetClip(clipIndex);
            if (model.Nodes.Count == 0)
                throw new NativeAbortException(DqixThumbnailFallbackReason.NativeParseFailed,
                    "Animated native model has no nodes to pose.");
            DqixModelPose pose;
            try { pose = DqixModelPoseBuilder.Build(model, clip.Animation, seconds * Rate); }
            catch (OperationCanceledException) { throw; }
            catch (Exception error)
            {
                throw new NativeAbortException(DqixThumbnailFallbackReason.NativeParseFailed,
                    "Native skeletal pose evaluation failed: " + error.Message);
            }
            ApplyPositions(pose);
            if (HasMaterialAnimation)
            {
                int materialFrame = DqixModelSkin.ClipMaterialFrame(clip.Synthetic, seconds);
                DqixModelSkin.ApplyMaterialAnimation(mesh, materialFrame);
            }
            else DqixModelSkin.RestoreMaterialBase(mesh);
        }

        public override void ApplyRestFrame()
        {
            DqixModelSkin.RestoreMaterialBase(mesh);
            ApplyPositions(null);
        }

        public override void ApplyMaterialFrame(int frame)
        {
            DqixModelSkin.ApplyMaterialAnimation(mesh, frame);
        }

        public override DqixModelFrame Render(bool ignoreAlpha)
        {
            DqixThumbnailRenderOptions ro = master.RenderOptions ?? DqixThumbnailRenderOptions.CanonicalMaster();
            DqixModelCamera camera = DqixModelThumbnailFraming.Frame(mesh, ro.Yaw, ro.Pitch,
                DqixThumbnailContract.MasterWidth, DqixThumbnailContract.MasterHeight);
            camera.FieldOfView = ro.FieldOfView;
            DqixModelRasterOptions options = RasterOptions(ro, ignoreAlpha);
            if (!AllowTurnedYaw) options.FallbackTurnedYawWhenBlank = false;
            var frame = new DqixModelFrame(DqixThumbnailContract.MasterWidth, DqixThumbnailContract.MasterHeight);
            DqixModelRasterizer.Render(frame, camera, mesh.Parts,
                delegate(DqixModelPart part)
                {
                    DqixModelTexture found;
                    return textures.TryGetValue(part.MaterialIndex, out found) ? found : null;
                }, options, token);
            return frame;
        }
    }

    // ------------------------------------------------------------------------------------
    // Converter fallback path
    // ------------------------------------------------------------------------------------
    bool TryConverterMaster(DqixModelContext context, DqixThumbnailIdentity master, CancellationToken token,
        out Bitmap image, out bool visible, out DqixThumbnailResolvedPose resolvedPose,
        out string failureReason, out string failureDetail, out int frameEvaluations)
    {
        image = null; visible = false; resolvedPose = new DqixThumbnailResolvedPose();
        failureReason = ""; failureDetail = ""; frameEvaluations = 0;
        DqixModelResult result = null;
        DqixModelResult restFallback = null;
        string lastError = null;
        bool hasStatedClips = context.Animations != null && context.Animations.Count > 0;
        if (hasStatedClips)
        {
            try { result = resources.Load(context, false, token, null); }
            catch (OperationCanceledException) { throw; }
            catch (Exception error) { lastError = error.Message; result = null; }
            if (result == null || result.Mesh == null || result.Mesh.Parts == null || result.Mesh.Parts.Count == 0)
            {
                try { restFallback = resources.LoadThumbnail(context, token, null); }
                catch (OperationCanceledException) { throw; }
                catch (Exception error) { lastError = error.Message; restFallback = null; }
                if (restFallback != null && restFallback.Mesh != null && restFallback.Mesh.Parts != null && restFallback.Mesh.Parts.Count > 0)
                    result = restFallback;
            }
        }
        else
        {
            try { result = resources.LoadThumbnail(context, token, null); }
            catch (OperationCanceledException) { throw; }
            catch (Exception error) { lastError = error.Message; result = null; }
        }
        token.ThrowIfCancellationRequested();
        if (result == null || result.Mesh == null || result.Mesh.Parts == null || result.Mesh.Parts.Count == 0)
        {
            if (lastError != null)
            {
                failureReason = IsConverterUnavailable(lastError) ? "ConverterUnavailable" : "ConverterFailed";
                failureDetail = Bound(lastError);
            }
            else
            {
                failureReason = "EmptyGeometry";
                failureDetail = "Converter produced no verified drawable geometry.";
            }
            return false;
        }
        DqixModelRasterOptions ignoreOptions = RasterOptions(master.RenderOptions, true);
        DqixModelRasterOptions realOptions = RasterOptions(master.RenderOptions, false);
        if (master.Pose != null && !master.Pose.AllowTurnedYawFallback)
        {
            ignoreOptions.FallbackTurnedYawWhenBlank = false;
            realOptions.FallbackTurnedYawWhenBlank = false;
        }
        DqixModelMesh mesh = result.Mesh;
        bool pinPrimary = false, pinFallback = false;
        try
        {
            string primaryDirectory = result.CacheDirectory;
            if (!String.IsNullOrEmpty(primaryDirectory)) { resources.PinCacheDirectory(primaryDirectory); pinPrimary = true; }
            if (restFallback != null && !Object.ReferenceEquals(restFallback, result))
            {
                string fallbackDirectory = restFallback.CacheDirectory;
                if (!String.IsNullOrEmpty(fallbackDirectory) && !String.Equals(fallbackDirectory, primaryDirectory, StringComparison.OrdinalIgnoreCase))
                { resources.PinCacheDirectory(fallbackDirectory); pinFallback = true; }
            }
            var adapter = new ConverterAdapter(mesh, realOptions, ignoreOptions,
                master.RenderOptions.Yaw, master.RenderOptions.Pitch, master.RenderOptions.FieldOfView,
                DqixThumbnailContract.MasterWidth, DqixThumbnailContract.MasterHeight, token,
                master.Pose != null && String.Equals(master.Pose.ClipPolicy, "stand-else-idle", StringComparison.Ordinal));
            DqixModelFrame frame;
            frame = RunPoseRule(adapter, master.Pose ?? new DqixThumbnailPoseChoice(),
                realOptions, ignoreOptions, token, out resolvedPose, out frameEvaluations);
            MakeStraightAlpha(frame);
            image = DqixModelWindowsGeometry.ToBitmap(frame);
            visible = HasNonBackgroundPixel(image, master.RenderOptions);
            return true;
        }
        finally
        {
            if (pinPrimary) resources.UnpinCacheDirectory(result.CacheDirectory);
            if (pinFallback) resources.UnpinCacheDirectory(restFallback.CacheDirectory);
        }
    }

    // Shared converter pose-rule entry used by the legacy preview path and by the generator fallback.
    internal static DqixModelFrame RenderConverterPose(DqixModelMesh mesh, int maxWidth, int maxHeight,
        DqixModelRasterOptions realOptions, DqixModelRasterOptions ignoreOptions,
        double yaw, double pitch, double fieldOfView, CancellationToken token, out DqixThumbnailResolvedPose resolvedPose)
    {
        int frameEvaluations;
        return RenderConverterPose(mesh, maxWidth, maxHeight, realOptions, ignoreOptions, yaw, pitch, fieldOfView, token, out resolvedPose, out frameEvaluations);
    }

    internal static DqixModelFrame RenderConverterPose(DqixModelMesh mesh, int maxWidth, int maxHeight,
        DqixModelRasterOptions realOptions, DqixModelRasterOptions ignoreOptions,
        double yaw, double pitch, double fieldOfView, CancellationToken token, out DqixThumbnailResolvedPose resolvedPose, out int frameEvaluations)
    {
        var adapter = new ConverterAdapter(mesh, realOptions, ignoreOptions, yaw, pitch, fieldOfView, maxWidth, maxHeight, token);
        return RunPoseRule(adapter, new DqixThumbnailPoseChoice(), realOptions, ignoreOptions, token, out resolvedPose, out frameEvaluations);
    }

    internal static Dictionary<int, DqixModelTexture> FileTextures(DqixModelMesh mesh, CancellationToken token)
    {
        Dictionary<int, DqixModelTexture> textures = new Dictionary<int, DqixModelTexture>();
        Dictionary<string, DqixModelTexture> texturesByPath = new Dictionary<string, DqixModelTexture>(StringComparer.OrdinalIgnoreCase);
        if (mesh == null || mesh.Parts == null) return textures;
        foreach (var part in mesh.Parts)
        {
            token.ThrowIfCancellationRequested();
            if (part == null || !part.HasTextureCoordinates || part.TexturePath == null) continue;
            try
            {
                string textureKey = part.TexturePath + "\n" + (part.TextureSHA256 ?? "");
                DqixModelTexture decoded;
                if (!texturesByPath.TryGetValue(textureKey, out decoded))
                {
                    if (!String.IsNullOrEmpty(part.TextureSHA256) &&
                        !String.Equals(DqixModelResources.Hash(part.TexturePath, token), part.TextureSHA256, StringComparison.OrdinalIgnoreCase))
                        continue;
                    decoded = DqixModelWindowsGeometry.LoadTexture(part.TexturePath);
                    DqixModelWindowsGeometry.ApplyAddressing(decoded, part);
                    texturesByPath[textureKey] = decoded;
                }
                textures[part.MaterialIndex] = decoded;
            }
            catch (Exception) { }
        }
        return textures;
    }

    sealed class ConverterAdapter : ThumbnailPoseAdapter
    {
        readonly DqixModelMesh mesh;
        readonly DqixModelRasterOptions realOptions, ignoreOptions;
        readonly double yaw, pitch, fieldOfView;
        readonly int maxWidth, maxHeight;
        readonly CancellationToken token;
        readonly bool preferStandIdle;
        public ConverterAdapter(DqixModelMesh mesh, DqixModelRasterOptions realOptions, DqixModelRasterOptions ignoreOptions,
            double yaw, double pitch, double fieldOfView, int maxWidth, int maxHeight, CancellationToken token, bool preferStandIdle = false)
        {
            this.mesh = mesh; this.realOptions = realOptions; this.ignoreOptions = ignoreOptions;
            this.yaw = yaw; this.pitch = pitch; this.fieldOfView = fieldOfView;
            this.maxWidth = maxWidth; this.maxHeight = maxHeight; this.token = token; this.preferStandIdle = preferStandIdle;
        }
        public override int FindStandOrFirst(out string clipRule)
        {
            clipRule = "none";
            if (mesh.Clips == null || mesh.Clips.Count == 0) return -1;
            for (int i = 0; i < mesh.Clips.Count; i++)
                if (mesh.Clips[i] != null && String.Equals(mesh.Clips[i].Name, "stand", StringComparison.Ordinal))
                { clipRule = "exact-stand"; return i; }
            if (preferStandIdle)
            {
                for (int i = 0; i < mesh.Clips.Count; i++)
                    if (mesh.Clips[i] != null && String.Equals(mesh.Clips[i].Name, "idle", StringComparison.Ordinal))
                    { clipRule = "exact-idle"; return i; }
                return -1;
            }
            if (mesh.Clips.Count > 0) { clipRule = "first-clip"; return 0; }
            return -1;
        }
        public override int FindExplicitClip(string clipName, int clipIndex)
        {
            if (mesh.Clips == null) return -1;
            if (!String.IsNullOrEmpty(clipName))
            {
                for (int i = 0; i < mesh.Clips.Count; i++)
                    if (mesh.Clips[i] != null && String.Equals(mesh.Clips[i].Name, clipName, StringComparison.Ordinal)) return i;
                return -1;
            }
            if (clipIndex >= 0 && clipIndex < mesh.Clips.Count) return clipIndex;
            return -1;
        }
        public override int EnsureClipCountForFallback() { return mesh.Clips == null ? 0 : mesh.Clips.Count; }
        public override string ClipNameAt(int index) { return mesh.Clips[index] == null ? "" : mesh.Clips[index].Name ?? ""; }
        public override bool HasMaterialAnimation
        {
            get
            {
                return mesh != null && ((mesh.MaterialTracks != null && mesh.MaterialTracks.Count > 0) ||
                    (mesh.PatternClips != null && mesh.PatternClips.Count > 0));
            }
        }
        public override double ClipFractionTime(int clipIndex, double fraction) { return DqixModelSkin.ClipFractionTime(mesh, clipIndex, fraction); }
        public override int ClipMaterialFrame(int clipIndex, double seconds)
        {
            if (clipIndex < 0 || clipIndex >= mesh.Clips.Count) return 0;
            return DqixModelSkin.ClipMaterialFrame(mesh.Clips[clipIndex], seconds);
        }
        public override int MaterialFrameAtFraction(double fraction) { return DqixModelSkin.MaterialFrameAtFraction(mesh, fraction); }
        public override void ApplyClipFrame(int clipIndex, double seconds)
        {
            if (mesh == null) return;
            if (DqixModelSkin.Supported(mesh)) DqixModelSkin.Pose(mesh, clipIndex, seconds, true);
            if (HasMaterialAnimation)
            {
                int materialFrame = clipIndex >= 0 && clipIndex < mesh.Clips.Count
                    ? DqixModelSkin.ClipMaterialFrame(mesh.Clips[clipIndex], seconds) : 0;
                DqixModelSkin.ApplyMaterialAnimation(mesh, materialFrame);
            }
            else DqixModelSkin.RestoreMaterialBase(mesh);
        }
        public override void ApplyRestFrame()
        {
            if (mesh == null) return;
            DqixModelSkin.RestoreMaterialBase(mesh);
            if (DqixModelSkin.Supported(mesh)) DqixModelSkin.Pose(mesh, -1, 0, true);
        }
        public override void ApplyMaterialFrame(int frame) { DqixModelSkin.ApplyMaterialAnimation(mesh, frame); }
        public override DqixModelFrame Render(bool ignoreAlpha)
        {
            DqixModelRasterOptions options = ignoreAlpha ? ignoreOptions : realOptions;
            DqixModelCamera camera = DqixModelThumbnailFraming.Frame(mesh, yaw, pitch, maxWidth, maxHeight);
            camera.FieldOfView = fieldOfView;
            Dictionary<int, DqixModelTexture> textures = FileTextures(mesh, token);
            var frame = new DqixModelFrame(maxWidth, maxHeight);
            DqixModelRasterizer.Render(frame, camera, mesh.Parts,
                delegate(DqixModelPart part) { DqixModelTexture found; return textures.TryGetValue(part.MaterialIndex, out found) ? found : null; },
                options, token);
            return frame;
        }
    }

    // ------------------------------------------------------------------------------------
    // Shared pose rule (moved out of DqixModelPreview.RenderModelThumbnailCore)
    // ------------------------------------------------------------------------------------
    abstract class ThumbnailPoseAdapter
    {
        public abstract int FindStandOrFirst(out string clipRule);
        public abstract int FindExplicitClip(string clipName, int clipIndex);
        public abstract int EnsureClipCountForFallback();
        public abstract string ClipNameAt(int index);
        public abstract bool HasMaterialAnimation { get; }
        public abstract double ClipFractionTime(int clipIndex, double fraction);
        public abstract int ClipMaterialFrame(int clipIndex, double seconds);
        public abstract int MaterialFrameAtFraction(double fraction);
        public abstract void ApplyClipFrame(int clipIndex, double seconds);
        public abstract void ApplyRestFrame();
        public abstract void ApplyMaterialFrame(int frame);
        public abstract DqixModelFrame Render(bool ignoreAlpha);
    }

    static DqixModelFrame RunPoseRule(ThumbnailPoseAdapter adapter, DqixThumbnailPoseChoice choice,
        DqixModelRasterOptions realOptions, DqixModelRasterOptions ignoreOptions, CancellationToken token,
        out DqixThumbnailResolvedPose pose, out int frameEvaluations)
    {
        choice = choice ?? new DqixThumbnailPoseChoice();
        pose = new DqixThumbnailResolvedPose { PoseKind = "rest", ClipRule = "none" };
        frameEvaluations = 0;
        DqixModelFrame frame = null;
        token.ThrowIfCancellationRequested();
        bool restOnly = String.Equals(choice.ClipPolicy, "rest", StringComparison.Ordinal);
        bool materialOnly = String.Equals(choice.ClipPolicy, "explicit", StringComparison.Ordinal) &&
            (choice.ClipIndex == -1 && String.Equals(choice.FramePolicy, "0-50-80-material", StringComparison.Ordinal));
        bool explicitPolicy = String.Equals(choice.ClipPolicy, "explicit", StringComparison.Ordinal);
        if (!restOnly && !materialOnly)
        {
            string rule = "none";
            int chosen;
            if (explicitPolicy) { rule = "explicit"; chosen = adapter.FindExplicitClip(choice.ClipName, choice.ClipIndex); }
            else chosen = adapter.FindStandOrFirst(out rule);
            if (chosen >= 0)
            {
                double[] fractions = Fractions(choice);
                for (int attempt = 0; attempt < fractions.Length; attempt++)
                {
                    double seconds = adapter.ClipFractionTime(chosen, fractions[attempt]);
                    adapter.ApplyClipFrame(chosen, seconds);
                    frame = adapter.Render(false);
                    frameEvaluations++;
                    if (frame.HasVisibleGeometry)
                    {
                        pose = new DqixThumbnailResolvedPose
                        {
                            PoseKind = "clip", ClipRule = rule, ClipIndex = chosen, ClipName = adapter.ClipNameAt(chosen),
                            FrameFraction = fractions[attempt], FrameAttempt = attempt,
                            UsedTurnedYawFallback = frame.UsedTurnedYawFallback
                        };
                        return frame;
                    }
                }
                if (String.Equals(choice.ClipPolicy, "stand-else-idle", StringComparison.Ordinal) &&
                    String.Equals(choice.FramePolicy, "first-frame", StringComparison.Ordinal))
                {
                    // A named Stand/Idle clip is always represented by its first frame. If that
                    // frame is alpha-hidden, retry that same frame without alpha only; do not
                    // silently substitute another clip or rest pose.
                    if (choice.AllowIgnoreAlphaFallback)
                    {
                        adapter.ApplyClipFrame(chosen, adapter.ClipFractionTime(chosen, 0.0));
                        frame = adapter.Render(true);
                        frameEvaluations++;
                        if (frame.HasVisibleGeometry)
                        {
                            pose = new DqixThumbnailResolvedPose
                            {
                                PoseKind = "clip", ClipRule = rule, ClipIndex = chosen, ClipName = adapter.ClipNameAt(chosen),
                                FrameFraction = 0.0, FrameAttempt = 0, UsedIgnoreAlphaFallback = true,
                                UsedTurnedYawFallback = frame.UsedTurnedYawFallback
                            };
                            return frame;
                        }
                    }
                    pose = new DqixThumbnailResolvedPose
                    {
                        PoseKind = "clip", ClipRule = rule, ClipIndex = chosen, ClipName = adapter.ClipNameAt(chosen),
                        FrameFraction = 0.0, FrameAttempt = 0
                    };
                    return frame;
                }
                if (choice.AllowOtherClipFallback)
                {
                    int total = adapter.EnsureClipCountForFallback();
                    for (int other = 0; other < total; other++)
                    {
                        if (other == chosen) continue;
                        for (int attempt = 0; attempt < fractions.Length; attempt++)
                        {
                            double seconds = adapter.ClipFractionTime(other, fractions[attempt]);
                            adapter.ApplyClipFrame(other, seconds);
                            frame = adapter.Render(false);
                            frameEvaluations++;
                            if (frame.HasVisibleGeometry)
                            {
                                pose = new DqixThumbnailResolvedPose
                                {
                                    PoseKind = "clip", ClipRule = rule, ClipIndex = other, ClipName = adapter.ClipNameAt(other),
                                    FrameFraction = fractions[attempt], FrameAttempt = attempt,
                                    UsedOtherClipFallback = true, UsedTurnedYawFallback = frame.UsedTurnedYawFallback
                                };
                                return frame;
                            }
                        }
                    }
                }
                if (choice.AllowIgnoreAlphaFallback)
                {
                    double fraction = 0.8;
                    double seconds = adapter.ClipFractionTime(chosen, fraction);
                    adapter.ApplyClipFrame(chosen, seconds);
                    frame = adapter.Render(true);
                    if (frame.HasVisibleGeometry)
                    {
                        pose = new DqixThumbnailResolvedPose
                        {
                            PoseKind = "clip", ClipRule = rule, ClipIndex = chosen, ClipName = adapter.ClipNameAt(chosen),
                            FrameFraction = fraction, FrameAttempt = 2,
                            UsedIgnoreAlphaFallback = true, UsedTurnedYawFallback = frame.UsedTurnedYawFallback
                        };
                        return frame;
                    }
                }
                if (choice.AllowRestFallback)
                {
                    adapter.ApplyRestFrame();
                    frame = adapter.Render(true);
                    if (frame.HasVisibleGeometry)
                    {
                        pose = new DqixThumbnailResolvedPose
                        {
                            PoseKind = "rest", ClipRule = "none", ClipIndex = -1, ClipName = "",
                            FrameFraction = -1, FrameAttempt = -1,
                            UsedRestFallback = true, UsedTurnedYawFallback = frame.UsedTurnedYawFallback
                        };
                        return frame;
                    }
                }
                // Every existing check produced no visible pixel. Try the fallback sample
                // positions on the chosen clip only; if all fail, keep the old blank result.
                DqixModelFrame blankFrame = frame;
                DqixThumbnailResolvedPose blankPose = pose;
                DqixModelFrame fallbackFrame;
                DqixThumbnailResolvedPose fallbackPose;
                if (TryClipFallback(adapter, chosen, fractions, choice, rule, out fallbackFrame, out fallbackPose, ref frameEvaluations, token))
                {
                    pose = fallbackPose;
                    return fallbackFrame;
                }
                pose = blankPose;
                return blankFrame;
            }
        }
        // Rest / no playable clip path, with optional material animation frames at 0/50/80.
        adapter.ApplyRestFrame();
        frame = adapter.Render(false);
        if (frame.HasVisibleGeometry)
        {
            pose = new DqixThumbnailResolvedPose
            {
                PoseKind = "rest", ClipRule = "none", ClipIndex = -1, ClipName = "",
                FrameFraction = -1, FrameAttempt = -1, UsedTurnedYawFallback = frame.UsedTurnedYawFallback
            };
            return frame;
        }
        if (!materialOnly && !adapter.HasMaterialAnimation)
        {
            frame = adapter.Render(true);
            if (frame.HasVisibleGeometry)
            {
                pose = new DqixThumbnailResolvedPose
                {
                    PoseKind = "rest", ClipRule = "none", ClipIndex = -1, ClipName = "",
                    FrameFraction = -1, FrameAttempt = -1, UsedIgnoreAlphaFallback = true,
                    UsedTurnedYawFallback = frame.UsedTurnedYawFallback
                };
            }
            return frame;
        }
        if (!adapter.HasMaterialAnimation)
        {
            frame = adapter.Render(true);
            if (frame.HasVisibleGeometry)
            {
                pose = new DqixThumbnailResolvedPose
                {
                    PoseKind = "material", ClipRule = "none", ClipIndex = -1, ClipName = "",
                    FrameFraction = -1, FrameAttempt = -1, UsedIgnoreAlphaFallback = true,
                    UsedTurnedYawFallback = frame.UsedTurnedYawFallback
                };
            }
            return frame;
        }
        double[] materialFractions = Fractions(choice);
        int lastFrame = 0;
        double lastFraction = materialFractions[materialFractions.Length - 1];
        for (int attempt = 0; attempt < materialFractions.Length; attempt++)
        {
            int materialFrame = adapter.MaterialFrameAtFraction(materialFractions[attempt]);
            lastFrame = materialFrame; lastFraction = materialFractions[attempt];
            adapter.ApplyMaterialFrame(materialFrame);
            frame = adapter.Render(false);
            frameEvaluations++;
            if (frame.HasVisibleGeometry)
            {
                pose = new DqixThumbnailResolvedPose
                {
                    PoseKind = "material", ClipRule = "none", ClipIndex = -1, ClipName = "",
                    FrameFraction = materialFractions[attempt], FrameAttempt = materialFrame,
                    UsedTurnedYawFallback = frame.UsedTurnedYawFallback
                };
                return frame;
            }
        }
        frame = adapter.Render(true);
        if (frame.HasVisibleGeometry)
        {
            pose = new DqixThumbnailResolvedPose
            {
                PoseKind = "material", ClipRule = "none", ClipIndex = -1, ClipName = "",
                FrameFraction = lastFraction, FrameAttempt = lastFrame,
                UsedIgnoreAlphaFallback = true, UsedTurnedYawFallback = frame.UsedTurnedYawFallback
            };
            return frame;
        }
        // The existing rest, material and ignore-alpha checks all produced no visible pixel.
        // Try the fallback material frames; if all fail, keep the old blank result.
        DqixModelFrame blankMaterialFrame = frame;
        DqixThumbnailResolvedPose blankMaterialPose = pose;
        DqixModelFrame materialFallbackFrame;
        DqixThumbnailResolvedPose materialFallbackPose;
        if (TryMaterialFallback(adapter, materialFractions, choice, out materialFallbackFrame, out materialFallbackPose, ref frameEvaluations, token))
        {
            pose = materialFallbackPose;
            return materialFallbackFrame;
        }
        pose = blankMaterialPose;
        return blankMaterialFrame;
    }

    static bool AllowsFallbackSampling(DqixThumbnailPoseChoice choice)
    {
        return !(String.Equals(choice.FramePolicy, "explicit", StringComparison.Ordinal) &&
            !double.IsNaN(choice.FrameFraction) && !double.IsInfinity(choice.FrameFraction));
    }

    static bool TryClipFallback(ThumbnailPoseAdapter adapter, int clipIndex, double[] fractions,
        DqixThumbnailPoseChoice choice, string rule, out DqixModelFrame frame,
        out DqixThumbnailResolvedPose pose, ref int frameEvaluations, CancellationToken token)
    {
        frame = null; pose = null;
        if (!AllowsFallbackSampling(choice)) return false;
        int[] originalFrames = new int[fractions.Length];
        for (int i = 0; i < fractions.Length; i++)
            originalFrames[i] = adapter.ClipMaterialFrame(clipIndex, adapter.ClipFractionTime(clipIndex, fractions[i]));
        int[] fallbackFrames = new int[FallbackFractions.Length];
        for (int i = 0; i < FallbackFractions.Length; i++)
            fallbackFrames[i] = adapter.ClipMaterialFrame(clipIndex, adapter.ClipFractionTime(clipIndex, FallbackFractions[i]));
        double[] unique = UniqueFallbackFractions(fractions, FallbackFractions, originalFrames, fallbackFrames);
        for (int i = 0; i < unique.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            double fraction = unique[i];
            double seconds = adapter.ClipFractionTime(clipIndex, fraction);
            adapter.ApplyClipFrame(clipIndex, seconds);
            frame = adapter.Render(false);
            frameEvaluations++;
            if (frame.HasVisibleGeometry)
            {
                pose = new DqixThumbnailResolvedPose
                {
                    PoseKind = "clip", ClipRule = rule, ClipIndex = clipIndex, ClipName = adapter.ClipNameAt(clipIndex),
                    FrameFraction = fraction, FrameAttempt = FallbackAttempt(fraction),
                    UsedTurnedYawFallback = frame.UsedTurnedYawFallback
                };
                return true;
            }
        }
        return false;
    }

    static bool TryMaterialFallback(ThumbnailPoseAdapter adapter, double[] fractions,
        DqixThumbnailPoseChoice choice, out DqixModelFrame frame, out DqixThumbnailResolvedPose pose,
        ref int frameEvaluations, CancellationToken token)
    {
        frame = null; pose = null;
        if (!AllowsFallbackSampling(choice)) return false;
        int[] originalFrames = new int[fractions.Length];
        for (int i = 0; i < fractions.Length; i++) originalFrames[i] = adapter.MaterialFrameAtFraction(fractions[i]);
        int[] fallbackFrames = new int[FallbackFractions.Length];
        for (int i = 0; i < FallbackFractions.Length; i++)
            fallbackFrames[i] = adapter.MaterialFrameAtFraction(FallbackFractions[i]);
        double[] unique = UniqueFallbackFractions(fractions, FallbackFractions, originalFrames, fallbackFrames);
        for (int i = 0; i < unique.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            double fraction = unique[i];
            int materialFrame = adapter.MaterialFrameAtFraction(fraction);
            adapter.ApplyMaterialFrame(materialFrame);
            frame = adapter.Render(false);
            frameEvaluations++;
            if (frame.HasVisibleGeometry)
            {
                pose = new DqixThumbnailResolvedPose
                {
                    PoseKind = "material", ClipRule = "none", ClipIndex = -1, ClipName = "",
                    FrameFraction = fraction, FrameAttempt = materialFrame,
                    UsedTurnedYawFallback = frame.UsedTurnedYawFallback
                };
                return true;
            }
        }
        return false;
    }

    // Fallback positions whose frame index is not already evaluated. The original 0/50/80
    // fractions always run unchanged; fallback positions append in order and duplicate frame
    // indices are skipped, so at most 12 unique frame evaluations run per animation.
    internal static double[] UniqueFallbackFractions(double[] originalFractions, double[] fallbackFractions,
        int[] originalFrames, int[] fallbackFrames)
    {
        var seen = new HashSet<int>();
        if (originalFrames != null)
            for (int i = 0; i < originalFrames.Length; i++) seen.Add(originalFrames[i]);
        var unique = new List<double>();
        if (fallbackFractions == null || fallbackFrames == null) return unique.ToArray();
        int count = Math.Min(fallbackFractions.Length, fallbackFrames.Length);
        for (int i = 0; i < count; i++)
            if (seen.Add(fallbackFrames[i])) unique.Add(fallbackFractions[i]);
        return unique.ToArray();
    }

    static int FallbackAttempt(double fraction)
    {
        for (int i = 0; i < FallbackFractions.Length; i++)
            if (FallbackFractions[i] == fraction) return 3 + i;
        return -1;
    }

    internal static double[] ThumbnailFractions(DqixThumbnailPoseChoice choice)
    {
        return Fractions(choice ?? new DqixThumbnailPoseChoice());
    }

    internal static double[] ThumbnailFallbackFractions()
    {
        return (double[])FallbackFractions.Clone();
    }

    static double[] Fractions(DqixThumbnailPoseChoice choice)
    {
        if (String.Equals(choice.FramePolicy, "first-frame", StringComparison.Ordinal)) return new double[] { 0.0 };
        if (String.Equals(choice.FramePolicy, "explicit", StringComparison.Ordinal) &&
            !double.IsNaN(choice.FrameFraction) && !double.IsInfinity(choice.FrameFraction))
        {
            double f = Math.Max(0.0, Math.Min(1.0, choice.FrameFraction));
            return new double[] { f };
        }
        return new double[] { 0.0, 0.5, 0.8 };
    }
}
