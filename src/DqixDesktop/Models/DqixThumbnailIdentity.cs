using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

// Shared thumbnail identity contract (Phase 2 / Phase 6, 2026-12-28).
// The identity is the only input to a thumbnail key. The scheduler and the cache call
// these methods instead of building key strings or size suffixes themselves.
public static class DqixThumbnailContract
{
    public const string IdentityVersion = "dqix-thumbnail-identity-1";
    public const string MasterStoreVersion = "dqix-thumbnail-master-1";
    public const int MasterWidth = 256;
    public const int MasterHeight = 256;
    public const int MinSize = 1;
    public const int MaxSize = 256;
}

// Stable description of the pose/frame request. It is known before generation, so the
// scheduler can deduplicate work before any pixels exist. The resolved clip/frame is
// recorded separately in DqixThumbnailResolvedPose after generation.
public sealed class DqixThumbnailPoseChoice
{
    // "stand-else-first": exact clip named "stand" if present, else clip index 0.
    // Monster contexts are canonicalized to "stand-else-idle" and "first-frame" by the
    // identity builder when their verified source is a nested enemy .mon package.
    // "rest": rest pose only, no clip frames.
    // "explicit": use ClipName or ClipIndex exactly (the "material" pose is selected
    //             with ClipIndex = -1 and PoseKind = "material").
    public string ClipPolicy = "stand-else-first";
    public string ClipName = "";
    public int ClipIndex = -1;
    public string FramePolicy = "0-50-80-real-alpha"; // "first-frame", "0-50-80-real-alpha", "0-50-80-material", "explicit", "rest"
    public double FrameFraction = -1.0;               // 0.0..1.0 only when FramePolicy == "explicit"
    public bool AllowOtherClipFallback = true;
    public bool AllowIgnoreAlphaFallback = true;
    public bool AllowRestFallback = true;
    public bool AllowTurnedYawFallback = true;

    public string CanonicalText()
    {
        var text = new StringBuilder();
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
}

public sealed class DqixThumbnailRenderOptions
{
    // Bump RecipeVersion when the visual recipe, camera recipe, fallback order, colour
    // or alpha rules change. Kept equal to DqixModelPreview.ThumbnailRasterVersion.
    public string RecipeVersion = "dqix-model-raster-12";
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
        CultureInfo inv = CultureInfo.InvariantCulture;
        var text = new StringBuilder();
        text.Append("recipeversion=").Append(RecipeVersion ?? "");
        text.Append(";yaw=").Append(Yaw.ToString("R", inv));
        text.Append(";pitch=").Append(Pitch.ToString("R", inv));
        text.Append(";turnedyaw=").Append(TurnedYaw.ToString("R", inv));
        text.Append(";fieldofview=").Append(FieldOfView.ToString("R", inv));
        text.Append(";background=").Append(BackgroundR.ToString(inv)).Append(',')
            .Append(BackgroundG.ToString(inv)).Append(',').Append(BackgroundB.ToString(inv));
        text.Append(";sampling=").Append(Sampling.ToString());
        text.Append(";lighting=").Append(Lighting ? "true" : "false");
        text.Append(";supersample=").Append(Supersample.ToString(inv));
        text.Append(";twosided=").Append(TwoSided ? "true" : "false");
        text.Append(";honordoublesided=").Append(HonorDoubleSided ? "true" : "false");
        text.Append(";drawtextured=").Append(DrawTextured ? "true" : "false");
        return text.ToString();
    }
}

public sealed class DqixThumbnailResolvedPose
{
    public string PoseKind = "";          // "clip", "rest" or "material"
    public string ClipRule = "";          // "exact-stand", "exact-idle", "first-clip", "explicit", "none"
    public int ClipIndex = -1;
    public string ClipName = "";
    public double FrameFraction = -1.0;   // 0.0, 0.5, 0.8 or a fallback position when resolved by policy
    public int FrameAttempt = -1;         // 0, 1, 2 for the 0/50/80 policy; 3..11 for fallback positions; material frame index otherwise
    public bool UsedOtherClipFallback;
    public bool UsedIgnoreAlphaFallback;
    public bool UsedRestFallback;
    public bool UsedTurnedYawFallback;

    public string CanonicalText()
    {
        CultureInfo inv = CultureInfo.InvariantCulture;
        var text = new StringBuilder();
        text.Append("posekind=").Append(PoseKind ?? "");
        text.Append(";cliprule=").Append(ClipRule ?? "");
        text.Append(";clipindex=").Append(ClipIndex.ToString(inv));
        text.Append(";clipname=").Append(ClipName ?? "");
        text.Append(";framefraction=").Append(FrameFraction.ToString("R", inv));
        text.Append(";frameattempt=").Append(FrameAttempt.ToString(inv));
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
    public string ContextId = "";          // DqixModelContext.Id
    public string SourceSha256 = "";       // lowercase 64 hex
    public string NativeSha256 = "";       // lowercase 64 hex
    public string InventorySha256 = "";    // context.InventorySHA256 or ""
    public string ConverterSha256 = "";    // DqixModelResources.ConverterSHA256
    public string GeometryVersion = "";    // DqixModelGeometry.Version
    public DqixThumbnailPoseChoice Pose = new DqixThumbnailPoseChoice();
    public DqixThumbnailRenderOptions RenderOptions = new DqixThumbnailRenderOptions();
    public int Width = DqixThumbnailContract.MasterWidth;
    public int Height = DqixThumbnailContract.MasterHeight;

    public bool IsMaster
    {
        get { return Width == DqixThumbnailContract.MasterWidth && Height == DqixThumbnailContract.MasterHeight; }
    }

    public string Fingerprint
    {
        get { return FingerprintFor(Width, Height); }
    }

    public string Key
    {
        get { return DqixThumbnailKey.Sha256Hex(Fingerprint); }
    }

    public string MasterKey
    {
        get
        {
            return DqixThumbnailKey.Sha256Hex(FingerprintFor(DqixThumbnailContract.MasterWidth, DqixThumbnailContract.MasterHeight));
        }
    }

    string FingerprintFor(int width, int height)
    {
        CultureInfo inv = CultureInfo.InvariantCulture;
        var text = new StringBuilder();
        text.Append(IdentityVersion ?? "").Append('\n');
        text.Append(ContextId ?? "").Append('\n');
        text.Append("source=").Append((SourceSha256 ?? "").ToLowerInvariant()).Append('\n');
        text.Append("native=").Append((NativeSha256 ?? "").ToLowerInvariant()).Append('\n');
        text.Append("inventory=").Append((InventorySha256 ?? "").ToLowerInvariant()).Append('\n');
        text.Append("converter=").Append((ConverterSha256 ?? "").ToLowerInvariant()).Append('\n');
        text.Append("geometry=").Append(GeometryVersion ?? "").Append('\n');
        text.Append("pose=").Append((Pose ?? new DqixThumbnailPoseChoice()).CanonicalText()).Append('\n');
        text.Append("render=").Append((RenderOptions ?? new DqixThumbnailRenderOptions()).CanonicalText()).Append('\n');
        text.Append("size=").Append(width.ToString(inv)).Append('x').Append(height.ToString(inv));
        return text.ToString();
    }

    DqixThumbnailIdentity Copy(int width, int height)
    {
        return new DqixThumbnailIdentity
        {
            IdentityVersion = IdentityVersion,
            ContextId = ContextId,
            SourceSha256 = SourceSha256,
            NativeSha256 = NativeSha256,
            InventorySha256 = InventorySha256,
            ConverterSha256 = ConverterSha256,
            GeometryVersion = GeometryVersion,
            Pose = CopyPose(Pose),
            RenderOptions = CopyRender(RenderOptions),
            Width = width,
            Height = height
        };
    }

    static DqixThumbnailPoseChoice CopyPose(DqixThumbnailPoseChoice source)
    {
        if (source == null) return new DqixThumbnailPoseChoice();
        return new DqixThumbnailPoseChoice
        {
            ClipPolicy = source.ClipPolicy,
            ClipName = source.ClipName,
            ClipIndex = source.ClipIndex,
            FramePolicy = source.FramePolicy,
            FrameFraction = source.FrameFraction,
            AllowOtherClipFallback = source.AllowOtherClipFallback,
            AllowIgnoreAlphaFallback = source.AllowIgnoreAlphaFallback,
            AllowRestFallback = source.AllowRestFallback,
            AllowTurnedYawFallback = source.AllowTurnedYawFallback
        };
    }

    static DqixThumbnailRenderOptions CopyRender(DqixThumbnailRenderOptions source)
    {
        if (source == null) return new DqixThumbnailRenderOptions();
        return new DqixThumbnailRenderOptions
        {
            RecipeVersion = source.RecipeVersion,
            Yaw = source.Yaw,
            Pitch = source.Pitch,
            TurnedYaw = source.TurnedYaw,
            FieldOfView = source.FieldOfView,
            BackgroundR = source.BackgroundR,
            BackgroundG = source.BackgroundG,
            BackgroundB = source.BackgroundB,
            Sampling = source.Sampling,
            Lighting = source.Lighting,
            Supersample = source.Supersample,
            TwoSided = source.TwoSided,
            HonorDoubleSided = source.HonorDoubleSided,
            DrawTextured = source.DrawTextured
        };
    }

    // Deep copy with fresh Pose/RenderOptions, used by the cache sentinel test and callers that
    // change one dependency field (for example SourceSha256) without mutating the original identity.
    public DqixThumbnailIdentity Clone()
    {
        return Copy(Width, Height);
    }

    public DqixThumbnailIdentity ToMaster()
    {
        return Copy(DqixThumbnailContract.MasterWidth, DqixThumbnailContract.MasterHeight);
    }

    public DqixThumbnailIdentity WithSize(int width, int height)
    {
        return Copy(ClampSize(width), ClampSize(height));
    }

    internal static int ClampSize(int value)
    {
        if (value < DqixThumbnailContract.MinSize) return DqixThumbnailContract.MinSize;
        if (value > DqixThumbnailContract.MaxSize) return DqixThumbnailContract.MaxSize;
        return value;
    }

    public static DqixThumbnailIdentity Master(DqixModelContext context,
        DqixThumbnailPoseChoice pose, DqixThumbnailRenderOptions renderOptions)
    {
        return Build(context, pose, renderOptions, DqixThumbnailContract.MasterWidth, DqixThumbnailContract.MasterHeight);
    }

    public static DqixThumbnailIdentity Display(DqixModelContext context,
        DqixThumbnailPoseChoice pose, DqixThumbnailRenderOptions renderOptions, int width, int height)
    {
        return Build(context, pose, renderOptions, ClampSize(width), ClampSize(height));
    }

    static DqixThumbnailIdentity Build(DqixModelContext context, DqixThumbnailPoseChoice pose,
        DqixThumbnailRenderOptions renderOptions, int width, int height)
    {
        if (context == null) throw new ArgumentNullException("context");
        DqixThumbnailPoseChoice effectivePose = CopyPose(pose);
        string modelSource = context.Source ?? "";
        if (modelSource.IndexOf("enemy.gp2 > ", StringComparison.OrdinalIgnoreCase) >= 0 &&
            modelSource.IndexOf(".mon > ", StringComparison.OrdinalIgnoreCase) >= 0 &&
            String.Equals(effectivePose.ClipPolicy, "stand-else-first", StringComparison.Ordinal) &&
            String.Equals(effectivePose.FramePolicy, "0-50-80-real-alpha", StringComparison.Ordinal))
        {
            effectivePose.ClipPolicy = "stand-else-idle";
            effectivePose.FramePolicy = "first-frame";
        }
        var identity = new DqixThumbnailIdentity
        {
            IdentityVersion = DqixThumbnailContract.IdentityVersion,
            ContextId = context.Id ?? "",
            SourceSha256 = (context.SourceSHA256 ?? "").ToLowerInvariant(),
            NativeSha256 = (context.NativeSHA256 ?? "").ToLowerInvariant(),
            InventorySha256 = (context.InventorySHA256 ?? "").ToLowerInvariant(),
            ConverterSha256 = (DqixModelResources.ConverterSHA256 ?? "").ToLowerInvariant(),
            GeometryVersion = DqixModelGeometry.Version ?? "",
            Pose = effectivePose,
            RenderOptions = renderOptions == null ? DqixThumbnailRenderOptions.CanonicalMaster() : CopyRender(renderOptions),
            Width = width,
            Height = height
        };
        return identity;
    }
}

public static class DqixThumbnailKey
{
    // Display memory cache key only. The master store and scheduler never use this key.
    public static string DisplayKey(string masterKey, int width, int height)
    {
        return (masterKey ?? "").ToLowerInvariant() + ":" +
            DqixThumbnailIdentity.ClampSize(width).ToString(CultureInfo.InvariantCulture) + "x" +
            DqixThumbnailIdentity.ClampSize(height).ToString(CultureInfo.InvariantCulture);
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
