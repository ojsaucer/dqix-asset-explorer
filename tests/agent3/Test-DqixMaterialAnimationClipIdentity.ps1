[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run with powershell.exe -STA.' }
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if ([String]::IsNullOrWhiteSpace($env:DQIX_COMPILE_CACHE)) {
    $env:DQIX_COMPILE_CACHE = 'J:\dqix-material-anim-2026-12-31\compile-cache'
}
if (!('DqixModelSkin' -as [type])) { & (Join-Path $root 'scripts\CompileAll2.ps1') 6>$null }
if (!('DqixModelSkin' -as [type])) { throw 'CompileAll2 did not load DqixModelSkin.' }

Add-Type -ReferencedAssemblies @('WindowsBase', 'System.Core', [DqixModelSkin].Assembly.Location) -TypeDefinition @'
using System;
public static class DqixMaterialAnimationClipIdentityProbe {
    static DqixModelMaterialTrack Track(string clip, bool uv, int frames) {
        var t = new DqixModelMaterialTrack { ClipName = clip, Material = "z045b_03", UV = uv, Frames = frames, Channels = new int[5][] };
        for (int c = 0; c < 5; c++) t.Channels[c] = new int[frames];
        return t;
    }
    static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    public static string Run() {
        var mesh = new DqixModelMesh();
        var appear = Track("appear", true, 15);
        appear.Channels[4][2] = 14043; appear.Channels[4][13] = 1170; appear.Channels[4][14] = 0;
        var stand = Track("stand", true, 21);
        stand.Channels[4][2] = 14746; stand.Channels[4][13] = 5734; stand.Channels[4][14] = 4915; stand.Channels[4][15] = 4096;
        var action = Track("attack0a", true, 21);
        var standColour = Track("stand", false, 21); standColour.Channels[4][13] = 31;
        mesh.MaterialTracks.Add(appear); mesh.MaterialTracks.Add(stand); mesh.MaterialTracks.Add(action); mesh.MaterialTracks.Add(standColour);
        Need(DqixModelSkin.SelectMaterialTrack(mesh, "z045b_03", "Stand", true) == stand, "Stand did not select its own UV track.");
        Need(DqixModelSkin.SelectMaterialTrack(mesh, "z045b_03", "attack0a", true) == action, "Action did not select its own UV track.");
        Need(DqixModelSkin.SelectMaterialTrack(mesh, "z045b_03", "stand", false) == standColour, "Stand colour track selection changed.");
        Need(DqixModelSkin.SelectMaterialTrack(mesh, "z045b_03", "unknown", true) == null, "Missing named clip borrowed another clip's track.");
        Need(DqixModelSkin.SelectMaterialTrack(mesh, "z045b_03", null, true) == appear, "Legacy no-clip overload no longer uses its first match.");
        Need(stand.Channels[4][13] == 5734 && stand.Channels[4][14] == 4915 && stand.Channels[4][15] == 4096, "Verified native Stand channel values changed.");
        var staticMesh = new DqixModelMesh();
        var staticPart = new DqixModelPart { MaterialName = "static" };
        staticPart.UV.Add(new System.Windows.Point(0.25, 0.75));
        staticMesh.Parts.Add(staticPart);
        DqixModelSkin.ApplyMaterialAnimation(staticMesh, "stand", 4);
        Need(staticPart.UV.Count == 1 && staticPart.UV[0].X == 0.25 && staticPart.UV[0].Y == 0.75, "No-animation model's static UV changed.");
        return "checks=7;stand=5734,4915,4096;action=clip-specific;legacy=preserved;staticUV=preserved";
    }
}
'@
$result = [DqixMaterialAnimationClipIdentityProbe]::Run()
Write-Output ("MATERIAL-CLIP-IDENTITY|" + $result)
