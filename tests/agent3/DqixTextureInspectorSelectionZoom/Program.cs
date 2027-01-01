using Avalonia;
using DqixAvalonia;
using DqixAvalonia.Views;

AppBuilder.Configure<App>().UsePlatformDetect().SetupWithoutStarting();
var panel = new TextureInspectorPanel(Path.GetTempPath());
var result = new DqixTextureInspectorResult { ModelId = "rom-free-selection-zoom" };
result.Textures.Add(new DqixTextureInspectorTexture { Identity = "texture-a", Name = "texture-a", Width = 16, Height = 16 });
result.Textures.Add(new DqixTextureInspectorTexture { Identity = "texture-b", Name = "texture-b", Width = 32, Height = 32 });
panel.SetResult(result);
if (!StringComparer.Ordinal.Equals(panel.SelectedTexture?.Identity, "texture-a"))
    throw new InvalidDataException("The first verified texture was not selected initially.");

panel.SetUvOverlayForProof(false, 3);
if (panel.ZoomLevel != 3) throw new InvalidDataException("The inspector did not set its live zoom state to 300%.");

panel.SelectTextureByIdentity("texture-b");
if (!StringComparer.Ordinal.Equals(panel.SelectedTexture?.Identity, "texture-b"))
    throw new InvalidDataException("Selecting the second texture did not update the selection.");
if (panel.ZoomLevel != 3)
    throw new InvalidDataException($"Selecting texture B reset the inspector zoom to {panel.ZoomLevel * 100}% instead of retaining 300%.");

Console.WriteLine("TEXTURE_SELECTION_ZOOM|PASS|A->300%->B|zoom=300%|ROM-free");
