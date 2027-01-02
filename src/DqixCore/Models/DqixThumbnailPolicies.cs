using System.Globalization;
using System.Text;

public enum DqixModelSampling
{
    Nearest,
    Bilinear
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
