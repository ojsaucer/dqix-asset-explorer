[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$dotnet = if ($env:DQIX_DOTNET) { $env:DQIX_DOTNET } else { 'dotnet' }
$renderProject = Join-Path $repo 'src\DqixRendering\DqixRendering.csproj'
$renderAssembly = Join-Path $repo 'src\DqixRendering\bin\Release\net10.0\Dqix.Rendering.dll'
& $dotnet build $renderProject -c Release -p:UseAppHost=false
if ($LASTEXITCODE -ne 0) { throw "Dqix.Rendering build failed with exit code $LASTEXITCODE" }
$temp = Join-Path ([IO.Path]::GetTempPath()) ('dqix-preview-session-' + [guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($temp) | Out-Null
try {
    $assemblyPath = [Security.SecurityElement]::Escape($renderAssembly)
    $project = @"
<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><ImplicitUsings>disable</ImplicitUsings><Nullable>disable</Nullable><UseAppHost>false</UseAppHost></PropertyGroup><ItemGroup><Reference Include="Dqix.Rendering"><HintPath>$assemblyPath</HintPath></Reference></ItemGroup></Project>
"@
    [IO.File]::WriteAllText((Join-Path $temp 'PreviewSessionTest.csproj'), $project)
    $program = @'
using System;
using System.Numerics;
using Dqix.Rendering;
static class Test
{
    static int checks;
    static void Check(bool ok, string name) { if (!ok) throw new Exception("FAIL: " + name); checks++; Console.WriteLine("PASS: " + name); }
    static int Pixel(double ndc, int size) { return (int)Math.Floor((ndc + 1.0) * 0.5 * size); }
    static void Main()
    {
        var session = new DqixPreviewSession(); int changes = 0; session.Changed += delegate { changes++; };
        Check(session.SetBackgroundColor(9, 31, 77), "valid background accepted");
        var backendSeen = session.RenderOptions;
        Check(backendSeen.BackgroundR == 9 && backendSeen.BackgroundG == 31 && backendSeen.BackgroundB == 77 && changes == 1,
            "background reaches the render options and requests redraw");
        Check(!session.SetBackgroundColor(-1, 0, 0) && !session.SetBackgroundColor(0, 0, 256) && changes == 1,
            "invalid background is refused without redraw");
        bool invalidBounds = !session.SetModelBounds(new Vector3(float.NaN, 0, 0), 1f);
        bool invalidCamera = !session.SetCameraState(0f, 0f, float.NaN);
        bool invalidFit = !session.Fit(float.NaN);
        bool invalidReset = !session.Reset(float.NaN);
        Check(invalidBounds && invalidCamera && invalidFit && invalidReset && changes == 1,
            "invalid camera and bounds input is refused without throwing");
        Check(!session.SetProjection((RenderProjectionMode)99, 4f) && !session.SetProjection(RenderProjectionMode.Orthographic, float.NaN),
            "invalid projection input is refused");
        Check(session.SetProjection(RenderProjectionMode.Orthographic, 8f), "orthographic projection accepted");
        session.SetModelBounds(new Vector3(1f, 2f, 3f), 4f);
        Check(session.Fit(16f / 9f), "fit accepts viewport aspect");
        double expectedDistance = 4.0 / Math.Sin(Math.Atan(Math.Tan(Math.PI / 8) * 1.0)) * 1.1;
        Check(Math.Abs(session.Distance - expectedDistance) < 1e-6, "fit matches established DqixModelCamera distance formula");
        Check(session.Reset(4f / 3f) && Math.Abs(session.Yaw - 0.5f) < 1e-7 && Math.Abs(session.Pitch - 0.15f) < 1e-7,
            "reset restores the established orbit values");
        Check(session.FrameVisiblePart(new Vector3(-2f, 5f, 1f), 2f, 1.5f)
            && session.ModelCenter == new Vector3(-2f, 5f, 1f) && session.ModelRadius == 2f,
            "visible-part framing uses supplied verified bounds");
        Check(session.Reset(1.5f) && session.ModelCenter == new Vector3(1f, 2f, 3f) && session.ModelRadius == 4f,
            "reset returns from visible-part framing to the full model bounds");

        var camera = session.GetCamera(16f / 9f);
        camera.ProjectionMode = RenderProjectionMode.Perspective;
        camera.FieldOfViewYDegrees = 57f; camera.Near = 0.02f; camera.Far = 250f;
        Matrix4x4 oldPerspective = Matrix4x4.CreatePerspectiveFieldOfView(
            Math.Max(1f, Math.Min(170f, camera.FieldOfViewYDegrees)) * (float)Math.PI / 180f,
            1600f / 900f, Math.Max(1e-5f, camera.Near), Math.Max(camera.Near + 1e-4f, camera.Far));
        Matrix4x4 sharedPerspective = RenderProjectionBuilder.Build(camera, 1600, 900);
        Check(oldPerspective.Equals(sharedPerspective), "perspective projection matrix is bit-identical to the previous builder");
        Matrix4x4 view = Matrix4x4.CreateLookAt(camera.Position, camera.Target, camera.Up);
        Matrix4x4 oldMvp = view * oldPerspective, newMvp = view * sharedPerspective;
        Vector3[] sample = { new Vector3(-1, 0, 0), new Vector3(0, 1, 0), new Vector3(1, -1, 2) };
        bool samePixels = true;
        foreach (Vector3 point in sample)
        {
            Vector4 a = Vector4.Transform(new Vector4(point, 1), oldMvp), b = Vector4.Transform(new Vector4(point, 1), newMvp);
            double ax = a.X / a.W, ay = a.Y / a.W, bx = b.X / b.W, by = b.Y / b.W;
            samePixels &= Pixel(ax, 1600) == Pixel(bx, 1600) && Pixel(ay, 900) == Pixel(by, 900);
        }
        Check(samePixels, "perspective sample pixel coordinates are unchanged");
        camera.ProjectionMode = RenderProjectionMode.Orthographic; camera.OrthographicSize = 8f;
        Matrix4x4 ortho = RenderProjectionBuilder.Build(camera, 1600, 900);
        Check(!ortho.Equals(sharedPerspective) && Math.Abs(ortho.M22 - 0.25f) < 1e-7,
            "orthographic mode switches to the requested vertical size");
        Console.WriteLine("PASS: " + checks + " preview session assertions");
    }
}
'@
    [IO.File]::WriteAllText((Join-Path $temp 'Program.cs'), $program)
    & $dotnet run --project (Join-Path $temp 'PreviewSessionTest.csproj') -c Release -p:UseAppHost=false
    if ($LASTEXITCODE -ne 0) { throw "Preview session contract test failed with exit code $LASTEXITCODE" }
    $previewSource = [IO.File]::ReadAllText((Join-Path $repo 'src\DqixDesktop\Models\DqixModelPreview.cs'))
    $rasterSource = [IO.File]::ReadAllText((Join-Path $repo 'src\DqixDesktop\Models\DqixModelRaster.cs'))
    $cameraSource = [IO.File]::ReadAllText((Join-Path $repo 'src\DqixCore\Models\DqixModelCamera.cs'))
    $sessionSource = [IO.File]::ReadAllText((Join-Path $repo 'src\DqixModelSession\DqixModelPreviewSession.cs'))
    $backendSource = [IO.File]::ReadAllText((Join-Path $repo 'src\DqixRendering.OpenGL\OpenGLRenderBackend.cs'))
    if ($previewSource -notmatch 'PreviewSessionChanged[\s\S]{0,800}raster\.BackgroundR\s*=\s*sessionOptions\.BackgroundR') { throw 'Preview session no longer copies background into raster options.' }
    if ($previewSource -notmatch 'options\.BackgroundR\s*=\s*\(byte\)raster\.BackgroundR') { throw 'Raster background no longer reaches the GPU render options.' }
    Write-Output 'PASS: desktop session adapter propagates background into raster options and redraws'
    if ($previewSource -notmatch 'camera\.ProjectionMode\s*=\s*raster\.ProjectionMode' -or $rasterSource -notmatch 'Dqix\.Rendering\.RenderProjectionMode' -or $backendSource -notmatch 'RenderProjectionBuilder\.Build\(camera, width, height\)') { throw 'The shared projection mode no longer reaches the OpenGL projection builder.' }
    Write-Output 'PASS: projection mode reaches the OpenGL render call'
    if ($sessionSource -notmatch 'Distance\s*=\s*FitDistance\(aspect\)' -or $sessionSource -notmatch 'Dqix\.Rendering\.PreviewCameraMath\.FitDistance\(Radius, aspect\)') { throw 'Fit no longer uses the shared model session and camera math path.' }
    Write-Output 'PASS: desktop fit uses the shared session and camera math'
    if ($sessionSource -notmatch 'public void Reset\(double aspect, double yaw\)[\s\S]{0,180}Fit\(aspect, false\)') { throw 'Model session reset no longer reuses its existing Fit method.' }
    Write-Output 'PASS: reset reuses the existing model session Fit method'
    if ($cameraSource -notmatch 'public void Fit\(double aspect\)[\s\S]{0,260}Distance\s*=\s*Radius / Math\.Sin\(Math\.Atan\(Math\.Tan\(Math\.PI / 8\) \* Math\.Min\(1, a\)\)\) \* 1\.1;' -or $previewSource -notmatch 'previewSession\.Fit\(\(float\)aspect\)') { throw 'Fit no longer preserves the verified camera formula and shared preview-session path.' }
    Write-Output 'PASS: desktop fit preserves the camera formula and shared preview-session path'
    if ($cameraSource -notmatch 'public void Reset\(double aspect\)[\s\S]{0,180}Fit\(aspect\)') { throw 'DqixModelCamera.Reset no longer reuses DqixModelCamera.Fit.' }
    Write-Output 'PASS: reset reuses the existing DqixModelCamera.Fit method'
} finally {
    Remove-Item -LiteralPath $temp -Recurse -Force -ErrorAction SilentlyContinue
}
