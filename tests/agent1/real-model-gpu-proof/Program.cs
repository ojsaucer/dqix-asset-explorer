using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Dqix.Rendering;
using Dqix.Rendering.OpenGL;
using Dqix.Working;

static class Program
{
    const int Width = 512, Height = 512;
    const byte BackgroundR = 28, BackgroundG = 32, BackgroundB = 42;

    static int Main(string[] args)
    {
        try
        {
            if (args.Length != 3) throw new ArgumentException("Usage: RealModelGpuProof <workspace-copy> <output-folder> <before|after>");
            string workspace = Path.GetFullPath(args[0]);
            string output = Path.GetFullPath(args[1]);
            bool after = String.Equals(args[2], "after", StringComparison.OrdinalIgnoreCase);
            Directory.CreateDirectory(output);
            var index = DqixSemanticIndex.Load(workspace, "");
            if (!String.Equals(index.Status, DqixSemanticIndex.StatusLoaded, StringComparison.Ordinal))
                throw new InvalidDataException("Semantic index is not loaded: " + index.StatusMessage);

            using var backend = new OpenGLRenderBackend();
            backend.Initialize();
            Console.WriteLine("GPU=" + backend.DescribeDevice());
            if (after && !Directory.Exists(Path.Combine(workspace, "UNPACKED", "data", "data", "map")))
                throw new InvalidDataException("Full-workspace render requires the map folder to be present.");
            var rows = new List<string> { "case\tdecoded_textures\tforeground_pixels\tpng" };
            var modelPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["d_h170c"] = "UNPACKED/data/data/pack_lv5/chara_pd.gp2!d_h170c.nsbmd",
                ["p_h050a"] = "UNPACKED/data/data/pack_lv5/chara_pc.gp2!p_h050a.nsbmd",
                ["p_h010f"] = "UNPACKED/data/data/pack_lv5/chara_pc.gp2!p_h010f.nsbmd",
                ["d_h000c"] = "UNPACKED/data/data/pack_lv5/chara_pd.gp2!d_h000c.nsbmd"
            };
            foreach (string modelCode in new[] { "d_h170c", "p_h050a", "p_h010f", "d_h000c" })
            {
                var model = DqixNsbmdSceneBuilder.ReadWorkspaceModel(workspace, modelPaths[modelCode]);
                var target = model.Textures.FirstOrDefault(texture => String.Equals(texture.Name, "d_h170a_00", StringComparison.OrdinalIgnoreCase));
                if (after && modelCode == "d_h170c")
                {
                    bool exactBindingExists = model.Materials.Any(material =>
                        String.Equals(material.TextureName, "d_h170a_00", StringComparison.OrdinalIgnoreCase)
                        && String.Equals(material.PaletteName, "d_h170a_00_pl", StringComparison.OrdinalIgnoreCase));
                    if (!exactBindingExists || target == null || target.Rgba == null
                        || String.IsNullOrEmpty(target.Bank) || !target.Bank.Contains("d_h170a.nsbtx", StringComparison.OrdinalIgnoreCase)
                        || String.IsNullOrEmpty(target.Provenance) || !target.Provenance.Contains("rule-chosen", StringComparison.OrdinalIgnoreCase)
                        || !target.Provenance.Contains("d_h170a", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("d_h170c did not bind exact texture/palette through rule-chosen d_h170a.nsbtx. texture="
                            + (target == null ? "missing" : target.Bank + ";" + target.Provenance));
                    Console.WriteLine("PASS d_h170c exact texture/palette bound from " + target.Bank + " provenance=" + target.Provenance);
                }
                var scene = DqixNsbmdSceneBuilder.Build(model);
                byte[] pixels = Render(backend, scene);
                int foreground = CountForeground(pixels);
                string file = (after ? "after-" : "before-") + modelCode + ".png";
                SavePng(Path.Combine(output, file), pixels);
                int decodedTextures = model.Textures.Count(texture => texture.Rgba != null);
                Console.WriteLine(modelCode + " decodedTextures=" + decodedTextures + " foreground=" + foreground + " png=" + file);
                foreach (string note in model.TextureResolutionNotes) Console.WriteLine("TEXTURE-REFUSAL " + modelCode + " " + note);
                rows.Add(modelCode + "\t" + decodedTextures + "\t" + foreground + "\t" + file);
            }

            if (after)
            {
                string isolatedPath = Path.Combine(output, "d_h170c-area-fallback-isolated.nsbmd");
                try
                {
                    File.WriteAllBytes(isolatedPath, DqixNsbmdSceneBuilder.ReadWorkspaceMemberBytes(workspace, modelPaths["d_h170c"]));
                    var isolatedModel = DqixNsbmdSceneBuilder.ReadWorkspaceModel(workspace, isolatedPath);
                    var refusal = isolatedModel.TextureResolutionNotes.FirstOrDefault(note =>
                        note.Contains("Area-bank fallback refused material", StringComparison.OrdinalIgnoreCase)
                        && note.Contains("Unsupported scene parameter tag", StringComparison.OrdinalIgnoreCase));
                    if (refusal == null) throw new InvalidDataException("Malformed area-bank data did not produce the expected per-material refusal.");
                    string refusalPng = "d_h170c-area-fallback-refused.png";
                    var refusalScene = DqixNsbmdSceneBuilder.Build(isolatedModel);
                    byte[] refusalPixels = Render(backend, refusalScene);
                    int refusalForeground = CountForeground(refusalPixels);
                    if (refusalForeground <= 0) throw new InvalidDataException("d_h170c did not render after the area-bank refusal.");
                    SavePng(Path.Combine(output, refusalPng), refusalPixels);
                    Console.WriteLine("PASS area fallback refused unresolved d_h170c material with a clear reason; rendered foreground="
                        + refusalForeground + "; png=" + refusalPng);
                    Console.WriteLine("AREA-REFUSAL=" + refusal);
                }
                finally
                {
                    if (File.Exists(isolatedPath)) File.Delete(isolatedPath);
                }
            }

            var monster = FindPlayableMonster(index, workspace);
            var playback = DqixPortableModelPlayback.Load(workspace, monster.ModelPath, monster.AnimationPath);
            int firstFrame = 0;
            int secondFrame = Math.Max(1, playback.Frames / 2);
            if (secondFrame >= playback.Frames) secondFrame = playback.Frames - 1;
            if (secondFrame == firstFrame) throw new InvalidDataException("Selected Stand/Idle clip has only one frame.");
            var firstPixels = Render(backend, playback.BuildScene(firstFrame));
            var secondPixels = Render(backend, playback.BuildScene(secondFrame));
            string firstName = "monster-" + monster.ModelCode + "-" + Safe(playback.Clip.Name) + "-frame-" + firstFrame.ToString("D3") + ".png";
            string secondName = "monster-" + monster.ModelCode + "-" + Safe(playback.Clip.Name) + "-frame-" + secondFrame.ToString("D3") + ".png";
            SavePng(Path.Combine(output, firstName), firstPixels);
            SavePng(Path.Combine(output, secondName), secondPixels);
            int difference = CountDifference(firstPixels, secondPixels);
            if (difference <= 0) throw new InvalidDataException("Real clip frames rendered identical pixels.");
            Console.WriteLine("MONSTER=" + monster.ModelCode + " model=" + monster.ModelPath + " clip=" + playback.Clip.Name
                + " frames=" + firstFrame + "," + secondFrame + " differencePixels=" + difference);
            Console.WriteLine("PNG=" + firstName);
            Console.WriteLine("PNG=" + secondName);
            rows.Add("monster-" + monster.ModelCode + "-" + playback.Clip.Name + "\tframe0/" + firstFrame + "\t" + difference + "\t" + firstName + ";" + secondName);
            File.WriteAllLines(Path.Combine(output, after ? "after.tsv" : "before.tsv"), rows);
            Console.WriteLine("RESULTS=" + Path.Combine(output, after ? "after.tsv" : "before.tsv"));
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error.ToString());
            return 1;
        }
    }

    static DqixSemanticEntity FindModel(DqixSemanticIndex index, string code)
    {
        var matches = index.Entities.Where(entity => entity.FindResourceByRole("model") is { } resource
            && DqixSemanticEntity.FileNameOf(resource.RelativePath).Equals(code + ".nsbmd", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (matches.Length != 1) throw new InvalidDataException("Expected one indexed model for " + code + "; found " + matches.Length + ".");
        return matches[0];
    }

    sealed class MonsterClip { public string ModelCode = "", ModelPath = "", AnimationPath = ""; }

    static MonsterClip FindPlayableMonster(DqixSemanticIndex index, string workspace)
    {
        foreach (var entity in index.Entities.Where(item => String.Equals(item.EntityType, "monster", StringComparison.OrdinalIgnoreCase)))
        {
            var model = entity.FindResourceByRole("model");
            if (model == null) continue;
            var animation = entity.Resources.FirstOrDefault(resource => String.Equals(resource.Role, "skeletal-animation", StringComparison.OrdinalIgnoreCase)
                && String.Equals(resource.Confidence, "verified", StringComparison.OrdinalIgnoreCase));
            if (animation == null) continue;
            try
            {
                var playback = DqixPortableModelPlayback.Load(workspace, model.RelativePath, animation.RelativePath);
                if (playback.Frames > 1) return new MonsterClip { ModelCode = entity.ModelCode, ModelPath = model.RelativePath, AnimationPath = animation.RelativePath };
            }
            catch (InvalidDataException) { }
        }
        throw new InvalidDataException("No indexed Monster entity has a verified skeletal-animation resource with a playable Stand/Idle clip.");
    }

    static byte[] Render(OpenGLRenderBackend backend, RenderScene scene)
    {
        backend.ReleaseScene();
        backend.UploadScene(scene);
        float radius = Math.Max(0.001f, scene.BoundsRadius);
        float aspect = Width / (float)Height;
        float distance = (float)PreviewCameraMath.FitDistance(radius, aspect);
        var camera = RenderCamera.FromOrbit(scene.BoundsCenter, radius, distance, 0.5f, 0.15f, 45f,
            Math.Max(0.0001f, radius * 0.01f), Math.Max(radius * 100f, distance + radius), Width, Height);
        var options = new RenderFrameOptions
        {
            Width = Width, Height = Height, DrawTextured = true, Lighting = true,
            BackgroundR = BackgroundR, BackgroundG = BackgroundG, BackgroundB = BackgroundB
        };
        try
        {
            RenderFrameResult frame = backend.RenderFrame(camera, options);
            return (byte[])frame.PixelsRgba.Clone();
        }
        finally { backend.ReleaseCurrent(); }
    }

    static int CountForeground(byte[] rgba)
    {
        int count = 0;
        for (int i = 0; i < rgba.Length; i += 4)
            if (rgba[i] != BackgroundR || rgba[i + 1] != BackgroundG || rgba[i + 2] != BackgroundB) count++;
        return count;
    }

    static int CountDifference(byte[] left, byte[] right)
    {
        if (left.Length != right.Length) throw new InvalidDataException("Frame byte counts differ.");
        int count = 0;
        for (int i = 0; i < left.Length; i += 4)
            if (left[i] != right[i] || left[i + 1] != right[i + 1] || left[i + 2] != right[i + 2] || left[i + 3] != right[i + 3]) count++;
        return count;
    }

    static void SavePng(string path, byte[] rgba)
    {
        byte[] bgra = new byte[rgba.Length];
        for (int i = 0; i < rgba.Length; i += 4)
        {
            bgra[i] = rgba[i + 2]; bgra[i + 1] = rgba[i + 1]; bgra[i + 2] = rgba[i]; bgra[i + 3] = rgba[i + 3];
        }
        using var bitmap = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
        var data = bitmap.LockBits(new Rectangle(0, 0, Width, Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int row = 0; row < Height; row++) Marshal.Copy(bgra, row * Width * 4, IntPtr.Add(data.Scan0, row * data.Stride), Width * 4);
        }
        finally { bitmap.UnlockBits(data); }
        bitmap.Save(path, ImageFormat.Png);
    }

    static string Safe(string value)
    {
        var chars = (value ?? "clip").Select(character => Char.IsLetterOrDigit(character) || character == '-' || character == '_' ? character : '_').ToArray();
        return new string(chars);
    }
}
