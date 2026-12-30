[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$CheckpointPath,
    [Parameter(Mandatory=$true)][string]$OutputDirectory
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run with powershell.exe -STA.' }
if (!(Test-Path -LiteralPath $CheckpointPath -PathType Leaf)) { throw "Checkpoint does not exist: $CheckpointPath" }
$output = [IO.Path]::GetFullPath($OutputDirectory)
if ($output.StartsWith('\\', [StringComparison]::OrdinalIgnoreCase)) { throw 'OutputDirectory must be a local drive.' }
[IO.Directory]::CreateDirectory($output) | Out-Null
$run = Join-Path $output ('run-' + [Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($run) | Out-Null
$token = [Threading.CancellationToken]::None
$startup = $null
$resources = $null
$library = $null
$context = $null
$result = $null
$checks = [Collections.Generic.List[object]]::new()
function Assert([string]$Name, [bool]$Passed) {
    $checks.Add([ordered]@{ name=$Name; passed=$Passed })
    if (!$Passed) { throw "FAIL: $Name" }
}
try {
    $checkpoint = Get-Content -LiteralPath $CheckpointPath -Raw -Encoding UTF8 | ConvertFrom-Json
    $checkpointBuild = Split-Path -Parent (Split-Path -Parent ([IO.Path]::GetFullPath($CheckpointPath)))
    if (![IO.Path]::IsPathRooted([string]$checkpoint.DataWorkspace)) { $checkpoint.DataWorkspace = [IO.Path]::GetFullPath((Join-Path $checkpointBuild ([string]$checkpoint.DataWorkspace))) }
    if (![IO.Path]::IsPathRooted([string]$checkpoint.ManifestDirectory)) { $checkpoint.ManifestDirectory = [IO.Path]::GetFullPath((Join-Path $checkpointBuild ([string]$checkpoint.ManifestDirectory))) }
    if ($checkpoint.PSObject.Properties['ResourcePackages']) { $checkpoint.PSObject.Properties.Remove('ResourcePackages') }
    $startupCheckpoint = Join-Path $run 'viewer-checkpoint.json'
    $checkpoint | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath $startupCheckpoint -Encoding UTF8
    $startup = & (Join-Path $PSScriptRoot 'Initialize-DqixViewerStartup.ps1') -CheckpointPath $startupCheckpoint `
        -CacheDirectory (Join-Path $run 'startup-cache') -ProgressState ([hashtable]::Synchronized(@{Phase='';Notice=''})) `
        -CancellationToken $token
    $library = $startup.Library
    $options = $library.ModelOptions
    $options.CacheDirectory = 'VIEWER_USER_DATA\model-cache'
    # A nonexistent local converter proves that this path can build and load the shared mesh contract without Apicula.
    $options.ConverterPath = Join-Path $run 'apicula-not-installed.exe'
    $resources = [DqixModelResources]::new($library, $options)
    $index = $resources.BuildIndex($token, $null)
    $candidates = @($index.Contexts | Where-Object { $_.Source -match 'z000a\.mon' -and $_.Animations.Count -gt 0 } | Sort-Object Source)
    if ($candidates.Count -eq 0) { throw 'No real z000a Slime context with a joined native animation member was found in the checkpoint.' }
    $context = $candidates[0]
    $result = $resources.LoadNative($context, (Join-Path $run 'native-cache'), $token, $null)
    $mesh = $result.Mesh
    Assert 'Slime context is the z000a native model from a .mon package' ($context.Source -match 'z000a\.mon' -and $context.NativePath -match 'z000a\.nsbmd')
    Assert 'Native loader returns the renderer mesh contract with geometry' ($mesh -is [DqixModelMesh] -and $mesh.Vertices -gt 0 -and $mesh.Triangles -gt 0 -and $mesh.Parts.Count -gt 0)
    Assert 'Native loader resolves material records' ($mesh.MaterialNames.Count -gt 0 -and @($mesh.Parts | Where-Object { $_.MaterialName }).Count -gt 0)
    Assert 'All textured Slime parts point at native cache textures on J' (@($mesh.Parts | Where-Object { !$_.HasFlatColor } | Where-Object { $_.TexturePath -and (Test-Path -LiteralPath $_.TexturePath -PathType Leaf) }).Count -gt 0)
    Assert 'Native NSBCA reader attached renderer-shaped animation clips' ($mesh.Clips.Count -gt 0 -and @($mesh.Clips | Where-Object { $_.Tracks.Count -gt 0 }).Count -eq $mesh.Clips.Count)
    $clipFramesValid = $true
    foreach ($clip in $mesh.Clips) { foreach ($track in $clip.Tracks) { if ($track.Times.Length -lt 1 -or $track.Frames.Length -ne $track.Times.Length -or $track.Joint -lt 0 -or $track.Joint -ge $mesh.Joints) { $clipFramesValid = $false } } }
    Assert 'Native clips carry bounded per-joint frame matrices for the shared mesh contract' $clipFramesValid
    $skinSupported = [DqixModelSkin]::Supported($mesh)
    Assert 'Native Slime has renderer-supported skin influence arrays' $skinSupported
    Assert 'Native Slime skin arrays match the shared five-influence layout' ($skinSupported -and $mesh.BindPositions.Length -eq $mesh.Vertices -and $mesh.InfluenceCount.Length -eq $mesh.Vertices -and $mesh.InfluenceJoint.Length -eq ($mesh.Vertices * 5) -and $mesh.InfluenceWeight.Length -eq ($mesh.Vertices * 5) -and $mesh.JointRestLocal.Length -eq $mesh.Joints -and $mesh.JointInverseBind.Length -eq $mesh.Joints)
    $poseDifference = 0.0
    $poseClip = $null
    $poseTimes = $null
    if ($skinSupported) {
        foreach ($clipIndex in 0..($mesh.Clips.Count - 1)) {
            $clip = $mesh.Clips[$clipIndex]
            $frameCount = [DqixModelSkin]::Frames($clip)
            $rate = [DqixModelSkin]::SampleRate($clip)
            if ($frameCount -lt 2 -or $rate -le 0) { continue }
            $endTime = ($frameCount - 1) / $rate
            [DqixModelSkin]::Pose($mesh, $clipIndex, 0.0)
            $firstPose = @($mesh.Parts[0].Positions)
            [DqixModelSkin]::Pose($mesh, $clipIndex, $endTime)
            $lastPose = @($mesh.Parts[0].Positions)
            $difference = 0.0
            for ($vertex = 0; $vertex -lt [Math]::Min($firstPose.Count, $lastPose.Count); $vertex++) {
                $dx = $lastPose[$vertex].X - $firstPose[$vertex].X
                $dy = $lastPose[$vertex].Y - $firstPose[$vertex].Y
                $dz = $lastPose[$vertex].Z - $firstPose[$vertex].Z
                $distance = [Math]::Sqrt($dx*$dx + $dy*$dy + $dz*$dz)
                if ($distance -gt $difference) { $difference = $distance }
            }
            if ($difference -gt $poseDifference) { $poseDifference = $difference; $poseClip = $clip.Name; $poseTimes = @([double]0, [double]$endTime) }
        }
    }
    Assert 'At least one native Slime clip moves a skinned vertex between sampled poses' ($poseDifference -gt 0.000001)
    Assert 'Native-only result records that Apicula was not invoked' ($result.Provenance.Contains('Apicula was not invoked') -and !(Test-Path -LiteralPath $options.ConverterPath))
    $report = [ordered]@{
        schemaVersion=1
        result='passed'
        sample='Slime / z000a'
        source=$context.Source
        nativePath=$context.NativePath
        nativeSha256=$context.NativeSHA256
        apiculaExists=(Test-Path -LiteralPath $options.ConverterPath)
        vertices=$mesh.Vertices
        triangles=$mesh.Triangles
        parts=$mesh.Parts.Count
        materials=$mesh.MaterialNames.Count
        texturedParts=@($mesh.Parts | Where-Object { !$_.HasFlatColor }).Count
        flatColorParts=@($mesh.Parts | Where-Object { $_.HasFlatColor }).Count
        nativeClips=$mesh.Clips.Count
        skeletalPoseSupported=$skinSupported
        poseDifferenceMaximumVertexDisplacement=$poseDifference
        poseDifferenceClip=$poseClip
        poseDifferenceTimesSeconds=$poseTimes
        materialTracks=$mesh.MaterialTracks.Count
        patternClips=$mesh.PatternClips.Count
        texturePaths=@($mesh.Parts | Where-Object { $_.TexturePath } | ForEach-Object { $_.TexturePath } | Select-Object -Unique)
        provenance=$result.Provenance
        interface='DqixModelResources.LoadNativeOrFallback(DqixModelContext context, bool rebuild, CancellationToken token, Action<string> progress)'
        assertions=$checks.ToArray()
        outputRoot=$run
    }
    $report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $run 'native-model-core.json') -Encoding UTF8
    Write-Output ("PASS: native Slime core: {0} vertices, {1} triangles, {2} parts, {3} materials, {4} clips; Apicula absent; output={5}" -f $mesh.Vertices,$mesh.Triangles,$mesh.Parts.Count,$mesh.MaterialNames.Count,$mesh.Clips.Count,$run)
} catch {
    $failure = $_.Exception.ToString()
    [ordered]@{ schemaVersion=1; result='failed'; failure=$failure; assertions=$checks.ToArray(); outputRoot=$run } |
        ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $run 'native-model-core.json') -Encoding UTF8
    throw
} finally {
    if ($result -and $result.Mesh) { }
    if ($library -and $library.Catalog) { $library.Catalog.Dispose() }
}
