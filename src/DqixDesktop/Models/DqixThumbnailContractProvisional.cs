using System;
using System.Drawing;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

// TEMPORARY CONTRACT BRIDGE (Agent 3 Phase 4 branch).
//
// Agent 1 owns src/DqixDesktop/Models/DqixThumbnailIdentity.cs and
// src/DqixDesktop/Models/DqixThumbnailGenerator.cs. Neither file exists at the Phase 4
// start point (release/v1.0-integration 92ac862), so the types fixed by
// docs/workbench/thumbnail-shared-interfaces-2026-12-27.md sections 3 and 6 are
// implemented here with the exact shared signatures. The scheduler and the model browser
// only call these signatures. Delete this file when Agent 1 lands the owned files.
//
// The generator here has no native decoder: it reports NativeDisabled, then runs the
// existing proven converter path and pose rule moved out of DqixModelPreview so the
// fallback stays identical during the Phase 4 cutover.

public static class DqixThumbnailContract
{
    public const string IdentityVersion = "dqix-thumbnail-identity-1";
    public const string MasterStoreVersion = "dqix-thumbnail-master-1";
    public const int MasterWidth = 256;
    public const int MasterHeight = 256;
    public const int MinSize = 1;
    public const int MaxSize = 256;
}

public sealed class DqixThumbnailPoseChoice
{
    public string ClipPolicy = "stand-else-first";
    public string ClipName = "";
    public int ClipIndex = -1;
    public string FramePolicy = "0-50-80-real-alpha";
    public double FrameFraction = -1.0;
    public bool AllowOtherClipFallback = true;
    public bool AllowIgnoreAlphaFallback = true;
    public bool AllowRestFallback = true;
    public bool AllowTurnedYawFallback = true;

    public string CanonicalText()
    {
        StringBuilder text = new StringBuilder();
        text.Append("clippolicy=").Append(ClipPolicy ?? "");
        text.Append(";clipname=").Append(ClipName ?? "");
        text.Append(";clipindex=").Append(ClipIndex.ToString(CultureInfo.InvariantCulture));
        text.Append(";framepolicy=").Append(FramePolicy ?? "");
        text.Append(";framefraction=").Append(FrameFraction.ToString("R", CultureInfo.InvariantCulture));
        text.Append(";allowotherclipfallback=").Append(AllowOtherClipFallback ? "true" : "false");
        text.Append(";allowignorealphafallback=").Append(AllowIgnoreAlphaFallback ? "true" : "false");
        text.Append(";allowrestfallback=").Append(AllowRestFallback ? "true" : "false");
        text.Append(";allowturnedyawfallback=").Append(AllowTurnedYawFallback ? "true" : "false");
        return text.ToString();
    }

    public DqixThumbnailPoseChoice Clone()
    {
        DqixThumbnailPoseChoice copy = new DqixThumbnailPoseChoice();
        copy.ClipPolicy = ClipPolicy; copy.ClipName = ClipName; copy.ClipIndex = ClipIndex;
        copy.FramePolicy = FramePolicy; copy.FrameFraction = FrameFraction;
        copy.AllowOtherClipFallback = AllowOtherClipFallback;
        copy.AllowIgnoreAlphaFallback = AllowIgnoreAlphaFallback;
        copy.AllowRestFallback = AllowRestFallback;
        copy.AllowTurnedYawFallback = AllowTurnedYawFallback;
        return copy;
    }
}

public sealed class DqixThumbnailRenderOptions
{
    public string RecipeVersion = "dqix-model-raster-11";
    public double Yaw = 0.5;
    public double Pitch = 0.15;
    public double TurnedYaw = 0.0;
    public double FieldOfView = 45.0;
    public int BackgroundR = 28;
    public int BackgroundG = 32;
    public int BackgroundB = 42;
    public DqixModelSampling Sampling = DqixModelSampling.Nearest;
    public bool Lighting = false;
    public int Supersample = 1;
    public bool TwoSided = false;
    public bool HonorDoubleSided = true;
    public bool DrawTextured = true;

    public static DqixThumbnailRenderOptions CanonicalMaster()
    {
        return new DqixThumbnailRenderOptions();
    }

    public string CanonicalText()
    {
        StringBuilder text = new StringBuilder();
        text.Append("recipeversion=").Append(RecipeVersion ?? "");
        text.Append(";yaw=").Append(Yaw.ToString("R", CultureInfo.InvariantCulture));
        text.Append(";pitch=").Append(Pitch.ToString("R", CultureInfo.InvariantCulture));
        text.Append(";turnedyaw=").Append(TurnedYaw.ToString("R", CultureInfo.InvariantCulture));
        text.Append(";fieldofview=").Append(FieldOfView.ToString("R", CultureInfo.InvariantCulture));
        text.Append(";background=").Append(BackgroundR.ToString(CultureInfo.InvariantCulture)).Append(',')
            .Append(BackgroundG.ToString(CultureInfo.InvariantCulture)).Append(',')
            .Append(BackgroundB.ToString(CultureInfo.InvariantCulture));
        text.Append(";sampling=").Append(Sampling.ToString());
        text.Append(";lighting=").Append(Lighting ? "true" : "false");
        text.Append(";supersample=").Append(Supersample.ToString(CultureInfo.InvariantCulture));
        text.Append(";twosided=").Append(TwoSided ? "true" : "false");
        text.Append(";honordoublesided=").Append(HonorDoubleSided ? "true" : "false");
        text.Append(";drawtextured=").Append(DrawTextured ? "true" : "false");
        return text.ToString();
    }

    public DqixThumbnailRenderOptions Clone()
    {
        DqixThumbnailRenderOptions copy = new DqixThumbnailRenderOptions();
        copy.RecipeVersion = RecipeVersion; copy.Yaw = Yaw; copy.Pitch = Pitch; copy.TurnedYaw = TurnedYaw;
        copy.FieldOfView = FieldOfView; copy.BackgroundR = BackgroundR; copy.BackgroundG = BackgroundG; copy.BackgroundB = BackgroundB;
        copy.Sampling = Sampling; copy.Lighting = Lighting; copy.Supersample = Supersample;
        copy.TwoSided = TwoSided; copy.HonorDoubleSided = HonorDoubleSided; copy.DrawTextured = DrawTextured;
        return copy;
    }
}

public sealed class DqixThumbnailResolvedPose
{
    public string PoseKind = "";
    public string ClipRule = "";
    public int ClipIndex = -1;
    public string ClipName = "";
    public double FrameFraction = -1.0;
    public int FrameAttempt = -1;
    public bool UsedOtherClipFallback;
    public bool UsedIgnoreAlphaFallback;
    public bool UsedRestFallback;
    public bool UsedTurnedYawFallback;

    public string CanonicalText()
    {
        StringBuilder text = new StringBuilder();
        text.Append("posekind=").Append(PoseKind ?? "");
        text.Append(";cliprule=").Append(ClipRule ?? "");
        text.Append(";clipindex=").Append(ClipIndex.ToString(CultureInfo.InvariantCulture));
        text.Append(";clipname=").Append(ClipName ?? "");
        text.Append(";framefraction=").Append(FrameFraction.ToString("R", CultureInfo.InvariantCulture));
        text.Append(";frameattempt=").Append(FrameAttempt.ToString(CultureInfo.InvariantCulture));
        text.Append(";usedotherclipfallback=").Append(UsedOtherClipFallback ? "true" : "false");
        text.Append(";usedignorealphafallback=").Append(UsedIgnoreAlphaFallback ? "true" : "false");
        text.Append(";usedrestfallback=").Append(UsedRestFallback ? "true" : "false");
        text.Append(";usedturnedyawfallback=").Append(UsedTurnedYawFallback ? "true" : "false");
        return text.ToString();
    }
}

public sealed class DqixThumbnailIdentity
{
    public string IdentityVersion = DqixThumbnailContract.IdentityVersion;
    public string ContextId = "";
    public string SourceSha256 = "";
    public string NativeSha256 = "";
    public string InventorySha256 = "";
    public string ConverterSha256 = "";
    public string GeometryVersion = "";
    public DqixThumbnailPoseChoice Pose = new DqixThumbnailPoseChoice();
    public DqixThumbnailRenderOptions RenderOptions = new DqixThumbnailRenderOptions();
    public int Width = DqixThumbnailContract.MasterWidth;
    public int Height = DqixThumbnailContract.MasterHeight;

    public bool IsMaster { get { return Width == DqixThumbnailContract.MasterWidth && Height == DqixThumbnailContract.MasterHeight; } }

    public string Fingerprint { get { return BuildFingerprint(Width, Height); } }

    public string Key { get { return DqixThumbnailKey.Sha256Hex(Fingerprint); } }

    public string MasterKey
    {
        get { return DqixThumbnailKey.Sha256Hex(BuildFingerprint(DqixThumbnailContract.MasterWidth, DqixThumbnailContract.MasterHeight)); }
    }

    string BuildFingerprint(int width, int height)
    {
        StringBuilder text = new StringBuilder();
        text.Append(IdentityVersion ?? "").Append('\n');
        text.Append(ContextId ?? "").Append('\n');
        text.Append("source=").Append((SourceSha256 ?? "").ToLowerInvariant()).Append('\n');
        text.Append("native=").Append((NativeSha256 ?? "").ToLowerInvariant()).Append('\n');
        text.Append("inventory=").Append((InventorySha256 ?? "").ToLowerInvariant()).Append('\n');
        text.Append("converter=").Append((ConverterSha256 ?? "").ToLowerInvariant()).Append('\n');
        text.Append("geometry=").Append(GeometryVersion ?? "").Append('\n');
        text.Append("pose=").Append((Pose ?? new DqixThumbnailPoseChoice()).CanonicalText()).Append('\n');
        text.Append("render=").Append((RenderOptions ?? new DqixThumbnailRenderOptions()).CanonicalText()).Append('\n');
        text.Append("size=").Append(width.ToString(CultureInfo.InvariantCulture)).Append('x').Append(height.ToString(CultureInfo.InvariantCulture));
        return text.ToString();
    }

    public DqixThumbnailIdentity Clone()
    {
        DqixThumbnailIdentity copy = new DqixThumbnailIdentity();
        copy.IdentityVersion = IdentityVersion;
        copy.ContextId = ContextId; copy.SourceSha256 = SourceSha256; copy.NativeSha256 = NativeSha256;
        copy.InventorySha256 = InventorySha256; copy.ConverterSha256 = ConverterSha256; copy.GeometryVersion = GeometryVersion;
        copy.Pose = Pose == null ? new DqixThumbnailPoseChoice() : Pose.Clone();
        copy.RenderOptions = RenderOptions == null ? new DqixThumbnailRenderOptions() : RenderOptions.Clone();
        copy.Width = Width; copy.Height = Height;
        return copy;
    }

    public DqixThumbnailIdentity ToMaster()
    {
        DqixThumbnailIdentity copy = Clone();
        copy.Width = DqixThumbnailContract.MasterWidth;
        copy.Height = DqixThumbnailContract.MasterHeight;
        return copy;
    }

    public DqixThumbnailIdentity WithSize(int width, int height)
    {
        DqixThumbnailIdentity copy = Clone();
        copy.Width = Math.Max(DqixThumbnailContract.MinSize, Math.Min(DqixThumbnailContract.MaxSize, width));
        copy.Height = Math.Max(DqixThumbnailContract.MinSize, Math.Min(DqixThumbnailContract.MaxSize, height));
        return copy;
    }

    public static DqixThumbnailIdentity Master(DqixModelContext context, DqixThumbnailPoseChoice pose, DqixThumbnailRenderOptions renderOptions)
    {
        if (context == null) throw new ArgumentNullException("context");
        DqixThumbnailIdentity identity = new DqixThumbnailIdentity();
        identity.ContextId = context.Id ?? "";
        identity.SourceSha256 = (context.SourceSHA256 ?? "").ToLowerInvariant();
        identity.NativeSha256 = (context.NativeSHA256 ?? "").ToLowerInvariant();
        identity.InventorySha256 = (context.InventorySHA256 ?? "").ToLowerInvariant();
        identity.ConverterSha256 = DqixModelResources.ConverterSHA256;
        identity.GeometryVersion = DqixModelGeometry.Version;
        identity.Pose = pose == null ? new DqixThumbnailPoseChoice() : pose.Clone();
        identity.RenderOptions = renderOptions == null ? DqixThumbnailRenderOptions.CanonicalMaster() : renderOptions.Clone();
        identity.Width = DqixThumbnailContract.MasterWidth;
        identity.Height = DqixThumbnailContract.MasterHeight;
        return identity;
    }

    public static DqixThumbnailIdentity Display(DqixModelContext context, DqixThumbnailPoseChoice pose, DqixThumbnailRenderOptions renderOptions, int width, int height)
    {
        DqixThumbnailIdentity identity = Master(context, pose, renderOptions);
        return identity.WithSize(width, height);
    }
}

public static class DqixThumbnailKey
{
    public static string DisplayKey(string masterKey, int width, int height)
    {
        return (masterKey ?? "") + ":" + width.ToString(CultureInfo.InvariantCulture) + "x" + height.ToString(CultureInfo.InvariantCulture);
    }

    public static string Sha256Hex(string text)
    {
        using (SHA256 sha = SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(text ?? ""));
            return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
        }
    }
}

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
}

public interface IDqixThumbnailGenerator
{
    string Name { get; }
    string Version { get; }
    DqixThumbnailGenerateResult GenerateMaster(DqixThumbnailRequest request, CancellationToken token);
}

// Converter-only provisional generator. It keeps the exact proven converter/pose rule that
// used to live in DqixModelPreview.RenderModelThumbnailCore, at the 256x256 master size.
public sealed class DqixThumbnailGenerator : IDqixThumbnailGenerator, IDisposable
{
    readonly DqixModelResources resources;

    public DqixThumbnailGenerator(DqixModelResources resources)
    {
        if (resources == null) throw new ArgumentNullException("resources");
        this.resources = resources;
    }

    public string Name { get { return "native+wrapper"; } }
    public string Version { get { return "converter:" + DqixModelResources.ConverterSHA256; } }

    public DqixThumbnailGenerateResult GenerateMaster(DqixThumbnailRequest request, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (request == null || request.Identity == null || request.Context == null)
            return Failure(DqixThumbnailFallbackReason.InvalidAsset, "InvalidAsset", "The thumbnail request has no identity or context.", 0);
        DqixModelContext context = request.Context;
        if (!String.IsNullOrEmpty(context.IndexError))
            return Failure(DqixThumbnailFallbackReason.InvalidAsset, "InvalidAsset", "The model index rejected this context.", 0);
        DateTime started = DateTime.UtcNow;
        System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        DqixModelResult result = null;
        DqixModelResult restFallback = null;
        bool hasStatedClips = context.Animations != null && context.Animations.Count > 0;
        try
        {
            if (hasStatedClips)
            {
                try { result = resources.Load(context, false, token, null); }
                catch (OperationCanceledException) { throw; }
                catch (Exception) { result = null; }
                if (result == null || result.Mesh == null || result.Mesh.Parts == null || result.Mesh.Parts.Count == 0)
                {
                    try { restFallback = resources.LoadThumbnail(context, token, null); }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception) { restFallback = null; }
                    if (restFallback != null && restFallback.Mesh != null && restFallback.Mesh.Parts != null && restFallback.Mesh.Parts.Count > 0)
                        result = restFallback;
                }
            }
            else
            {
                result = resources.LoadThumbnail(context, token, null);
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception error)
        {
            return Failure(DqixThumbnailFallbackReason.ConverterFailed, "ConverterFailed", Shorten(error.Message), clock.Elapsed.TotalMilliseconds);
        }
        token.ThrowIfCancellationRequested();
        if (result == null || result.Mesh == null || result.Mesh.Parts == null || result.Mesh.Parts.Count == 0)
        {
            DqixThumbnailGenerateResult empty = Failure(DqixThumbnailFallbackReason.EmptyGeometry, "EmptyGeometry",
                "The converter produced no drawable geometry.", clock.Elapsed.TotalMilliseconds);
            empty.Generator = DqixThumbnailGeneratorKind.Converter;
            empty.FallbackReason = DqixThumbnailFallbackReason.NativeDisabled;
            empty.FallbackDetail = "Native thumbnail path is not present in this build; converter fallback used.";
            return empty;
        }
        DqixModelRasterOptions rasterOptions = DqixModelBrowser.ThumbnailRasterOptions(256, 256);
        DqixModelRasterOptions realOptions = DqixModelBrowser.ThumbnailRasterOptions(256, 256);
        realOptions.FallbackIgnoreAlphaWhenBlank = false;
        DqixModelMesh mesh = result.Mesh;
        DqixModelFrame frame = null;
        DqixThumbnailResolvedPose resolved = new DqixThumbnailResolvedPose();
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
            if (mesh.Clips != null && mesh.Clips.Count > 0)
            {
                int clipIndex = DqixModelSkin.ThumbnailClipIndex(mesh);
                bool hasStand = false;
                if (mesh.Clips != null)
                    foreach (DqixModelClip clip in mesh.Clips)
                        if (clip != null && String.Equals(clip.Name, "stand", StringComparison.Ordinal)) { hasStand = true; break; }
                string clipRule = hasStand ? "exact-stand" : "first-clip";
                string clipName = clipIndex >= 0 && clipIndex < mesh.Clips.Count && mesh.Clips[clipIndex] != null ? (mesh.Clips[clipIndex].Name ?? "") : "";
                double[] fractions = new double[] { 0.0, 0.5, 0.8 };
                resolved.PoseKind = "clip"; resolved.ClipRule = clipRule; resolved.ClipIndex = clipIndex; resolved.ClipName = clipName;
                for (int attempt = 0; attempt < fractions.Length; attempt++)
                {
                    double seconds = DqixModelSkin.ClipFractionTime(mesh, clipIndex, fractions[attempt]);
                    ApplyClipFrame(mesh, clipIndex, seconds);
                    frame = RenderFrame(mesh, realOptions, token);
                    if (frame.HasVisibleGeometry)
                    {
                        resolved.FrameFraction = fractions[attempt]; resolved.FrameAttempt = attempt;
                        break;
                    }
                }
                if (!frame.HasVisibleGeometry)
                {
                    for (int other = 0; other < mesh.Clips.Count && !frame.HasVisibleGeometry; other++)
                    {
                        if (other == clipIndex) continue;
                        for (int attempt = 0; attempt < fractions.Length && !frame.HasVisibleGeometry; attempt++)
                        {
                            double seconds = DqixModelSkin.ClipFractionTime(mesh, other, fractions[attempt]);
                            ApplyClipFrame(mesh, other, seconds);
                            frame = RenderFrame(mesh, realOptions, token);
                            if (frame.HasVisibleGeometry)
                            {
                                resolved.PoseKind = "clip"; resolved.ClipRule = "other-clip"; resolved.ClipIndex = other;
                                resolved.ClipName = mesh.Clips[other] == null ? "" : (mesh.Clips[other].Name ?? "");
                                resolved.FrameFraction = fractions[attempt]; resolved.FrameAttempt = attempt;
                                resolved.UsedOtherClipFallback = true;
                            }
                        }
                    }
                }
                if (!frame.HasVisibleGeometry)
                {
                    double last = DqixModelSkin.ClipFractionTime(mesh, clipIndex, 0.8);
                    ApplyClipFrame(mesh, clipIndex, last);
                    frame = RenderFrame(mesh, rasterOptions, token);
                    if (frame.HasVisibleGeometry)
                    {
                        resolved.PoseKind = "clip"; resolved.ClipRule = clipRule; resolved.ClipIndex = clipIndex; resolved.ClipName = clipName;
                        resolved.FrameFraction = 0.8; resolved.FrameAttempt = 2; resolved.UsedIgnoreAlphaFallback = true;
                    }
                    else
                    {
                        DqixModelSkin.RestoreMaterialBase(mesh);
                        if (DqixModelSkin.Supported(mesh)) DqixModelSkin.Pose(mesh, -1, 0, true);
                        frame = RenderFrame(mesh, rasterOptions, token);
                        resolved.PoseKind = "rest"; resolved.ClipRule = "none"; resolved.ClipIndex = -1; resolved.ClipName = "";
                        resolved.FrameFraction = -1; resolved.FrameAttempt = -1;
                        resolved.UsedRestFallback = true; resolved.UsedIgnoreAlphaFallback = true;
                    }
                }
            }
            else
            {
                DqixModelSkin.RestoreMaterialBase(mesh);
                resolved.PoseKind = "rest"; resolved.ClipRule = "none";
                frame = RenderFrame(mesh, realOptions, token);
                if (frame.HasVisibleGeometry)
                {
                    resolved.FrameAttempt = 0;
                }
                else if (HasMaterialAnimation(mesh))
                {
                    double[] materialFractions = new double[] { 0.0, 0.5, 0.8 };
                    for (int attempt = 0; attempt < materialFractions.Length; attempt++)
                    {
                        int materialFrame = DqixModelSkin.MaterialFrameAtFraction(mesh, materialFractions[attempt]);
                        DqixModelSkin.ApplyMaterialAnimation(mesh, materialFrame);
                        frame = RenderFrame(mesh, realOptions, token);
                        if (frame.HasVisibleGeometry)
                        {
                            resolved.PoseKind = "material"; resolved.FrameFraction = materialFractions[attempt]; resolved.FrameAttempt = materialFrame;
                            break;
                        }
                    }
                    if (!frame.HasVisibleGeometry)
                    {
                        frame = RenderFrame(mesh, rasterOptions, token);
                        resolved.PoseKind = "material"; resolved.FrameFraction = 0.8; resolved.FrameAttempt = 2; resolved.UsedIgnoreAlphaFallback = true;
                    }
                }
                else
                {
                    frame = RenderFrame(mesh, rasterOptions, token);
                    resolved.FrameAttempt = 0; resolved.UsedIgnoreAlphaFallback = true;
                }
            }
        }
        catch (OperationCanceledException) { throw; }
        finally
        {
            if (pinPrimary) resources.UnpinCacheDirectory(result.CacheDirectory);
            if (pinFallback) resources.UnpinCacheDirectory(restFallback.CacheDirectory);
        }
        token.ThrowIfCancellationRequested();
        DqixThumbnailGenerateResult generated = new DqixThumbnailGenerateResult();
        generated.Success = true;
        generated.Visible = frame.HasVisibleGeometry;
        generated.Image = frame.ToBitmap();
        generated.Generator = DqixThumbnailGeneratorKind.Converter;
        generated.GeneratorVersion = DqixModelResources.ConverterSHA256;
        generated.FallbackReason = DqixThumbnailFallbackReason.NativeDisabled;
        generated.FallbackDetail = "Native thumbnail path is not present in this build; converter fallback used.";
        generated.ResolvedPose = resolved;
        generated.ElapsedMs = clock.Elapsed.TotalMilliseconds;
        return generated;
    }

    static DqixThumbnailGenerateResult Failure(DqixThumbnailFallbackReason fallback, string reason, string detail, double elapsedMs)
    {
        DqixThumbnailGenerateResult result = new DqixThumbnailGenerateResult();
        result.Success = false;
        result.Generator = DqixThumbnailGeneratorKind.Converter;
        result.FallbackReason = fallback == DqixThumbnailFallbackReason.InvalidAsset ? DqixThumbnailFallbackReason.NativeDisabled : fallback;
        result.FallbackDetail = "Native thumbnail path is not present in this build; converter fallback used.";
        result.FailureReason = reason;
        result.FailureDetail = Shorten(detail);
        result.ElapsedMs = elapsedMs;
        result.ResolvedPose = new DqixThumbnailResolvedPose();
        return result;
    }

    static string Shorten(string text)
    {
        if (String.IsNullOrEmpty(text)) return "";
        text = text.Replace('\r', ' ').Replace('\n', ' ');
        return text.Length <= 1024 ? text : text.Substring(0, 1024);
    }

    static bool HasMaterialAnimation(DqixModelMesh mesh)
    {
        return mesh != null && ((mesh.MaterialTracks != null && mesh.MaterialTracks.Count > 0) ||
            (mesh.PatternClips != null && mesh.PatternClips.Count > 0));
    }

    static void ApplyClipFrame(DqixModelMesh mesh, int clipIndex, double seconds)
    {
        if (mesh == null) return;
        if (DqixModelSkin.Supported(mesh)) DqixModelSkin.Pose(mesh, clipIndex, seconds, true);
        if (HasMaterialAnimation(mesh))
        {
            int materialFrame = clipIndex >= 0 && clipIndex < mesh.Clips.Count
                ? DqixModelSkin.ClipMaterialFrame(mesh.Clips[clipIndex], seconds)
                : 0;
            DqixModelSkin.ApplyMaterialAnimation(mesh, materialFrame);
        }
        else DqixModelSkin.RestoreMaterialBase(mesh);
    }

    static DqixModelFrame RenderFrame(DqixModelMesh mesh, DqixModelRasterOptions options, CancellationToken token)
    {
        DqixModelCamera camera = DqixModelThumbnailFraming.Frame(mesh,
            DqixModelThumbnailRecipe.CanonicalYaw, DqixModelThumbnailRecipe.CanonicalPitch, 256, 256);
        System.Collections.Generic.Dictionary<int, DqixModelTexture> textures = ThumbnailTextures(mesh, token);
        DqixModelFrame frame = new DqixModelFrame(256, 256,
            options.BackgroundR, options.BackgroundG, options.BackgroundB);
        DqixModelRasterizer.Render(frame, camera, mesh.Parts,
            delegate(DqixModelPart part) { DqixModelTexture found; return textures.TryGetValue(part.MaterialIndex, out found) ? found : null; },
            options, token);
        return frame;
    }

    static System.Collections.Generic.Dictionary<int, DqixModelTexture> ThumbnailTextures(DqixModelMesh mesh, CancellationToken token)
    {
        System.Collections.Generic.Dictionary<int, DqixModelTexture> textures = new System.Collections.Generic.Dictionary<int, DqixModelTexture>();
        System.Collections.Generic.Dictionary<string, DqixModelTexture> texturesByPath = new System.Collections.Generic.Dictionary<string, DqixModelTexture>(StringComparer.OrdinalIgnoreCase);
        if (mesh == null || mesh.Parts == null) return textures;
        foreach (DqixModelPart part in mesh.Parts)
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
                    decoded = DqixModelTexture.FromFile(part.TexturePath);
                    decoded.ApplyAddressing(part);
                    texturesByPath[textureKey] = decoded;
                }
                textures[part.MaterialIndex] = decoded;
            }
            catch (Exception) { }
        }
        return textures;
    }

    public void Dispose() { }
}
