<#
.SYNOPSIS
Exports one real rigged model as glTF 2.0 and asserts its structure.
.DESCRIPTION
Reads an NSBMD model and its NSBCA clip from the local TEXTURE_EFFECTS tree, which
Export-DqixTextures.ps1 writes from the prepared workspace's effect folder. It
asserts the node, mesh, skin, joint, animation and channel counts, that every
joint index is inside the joint list, that every inverse bind matrix value is
finite, and that the JSON parses. This is a real-checkpoint test: it needs that
tree, so it is not part of the ROM-free gate.
#>
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if (!$TestRoot) { $TestRoot = Join-Path $env:LOCALAPPDATA ('Temp\opencode\gltf-' + [Guid]::NewGuid().ToString('N').Substring(0, 6)) }

$modelPath = Join-Path $PSScriptRoot 'TEXTURE_EFFECTS\assets\a000006\files\ev999990400.nsbmd'
$clipPath = Join-Path $PSScriptRoot 'TEXTURE_EFFECTS\assets\a000006\files\ev999990400.nsbca'
foreach ($path in @($modelPath, $clipPath)) {
    if (!(Test-Path -LiteralPath $path)) {
        throw "Missing real checkpoint fixture: $path. Rebuild the tree with Export-DqixTextures.ps1 -InputPath <workspace>\UNPACKED\data\data\effect -OutputPath <repo>\TEXTURE_EFFECTS -FileFilter 'ev99*' -SkipConversions."
    }
}
if ($null -eq ('DqixGltfExport' -as [type])) { . (Join-Path $PSScriptRoot 'CompileAll2.ps1') }

$checks = [Collections.Generic.List[object]]::new()
function Assert([string]$Name, [bool]$Value) { $checks.Add([pscustomobject]@{ Test = $Name; Passed = $Value }); if (!$Value) { throw "FAIL: $Name" } }

$run = Join-Path ([IO.Path]::GetFullPath($TestRoot)) ('run_' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($run)
$destination = Join-Path $run 'gltf'
$result = [DqixGltfExport]::Export($modelPath, $clipPath, $destination)

Assert 'The export writes a glTF file and a binary buffer' ((Test-Path -LiteralPath $result.GltfPath) -and (Test-Path -LiteralPath $result.BinPath) -and $result.GltfBytes -gt 0 -and $result.BinBytes -gt 0)
$json = Get-Content -LiteralPath $result.GltfPath -Raw | ConvertFrom-Json
Assert 'The glTF JSON parses' ($json.asset.version -eq '2.0')
Assert 'Node count matches the reader' (@($json.nodes).Count -eq 15 -and $result.Nodes -eq 15)
Assert 'Mesh count matches the written meshes' (@($json.meshes).Count -eq 14 -and $result.Meshes -eq 14)
Assert 'There is one skin whose joint list covers every node' (@($json.skins).Count -eq 1 -and @($json.skins[0].joints).Count -eq 15)
$readerChannels = 0
foreach ($animation in [DqixNsbca]::Read([IO.File]::ReadAllBytes($clipPath), $clipPath)) {
    foreach ($track in $animation.Tracks) {
        if ($track.HasTranslation) { $readerChannels++ }
        if ($track.HasRotation) { $readerChannels++ }
        if ($track.HasScale) { $readerChannels++ }
    }
}
$writtenChannels = 0
foreach ($animation in @($json.animations)) { $writtenChannels += @($animation.channels).Count }
Assert 'Animation count matches the reader' (@($json.animations).Count -eq 1 -and $result.Animations -eq 1)
Assert "Channel count matches the reader ($readerChannels)" ($writtenChannels -eq $readerChannels -and $result.AnimationChannels -eq $readerChannels)

$binary = [IO.File]::ReadAllBytes($result.BinPath)
$jointAccessor = $json.accessors[$json.skins[0].inverseBindMatrices]
$ibmView = $json.bufferViews[$jointAccessor.bufferView]
$notFinite = 0
for ($i = 0; $i -lt ([int]$jointAccessor.count * 16); $i++) {
    $value = [BitConverter]::ToSingle($binary, [int]$ibmView.byteOffset + $i * 4)
    if ([double]::IsNaN($value) -or [double]::IsInfinity($value)) { $notFinite++ }
}
Assert 'Every inverse bind matrix value is finite' ($notFinite -eq 0 -and [int]$jointAccessor.count -eq 15)

$joints = @($json.skins[0].joints).Count
$maxJoint = -1
foreach ($mesh in @($json.meshes)) {
    foreach ($primitive in @($mesh.primitives)) {
        $accessor = $json.accessors[$primitive.attributes.JOINTS_0]
        $view = $json.bufferViews[$accessor.bufferView]
        for ($i = 0; $i -lt ([int]$accessor.count * 4); $i++) {
            $value = [BitConverter]::ToUInt16($binary, [int]$view.byteOffset + $i * 2)
            if ($value -gt $maxJoint) { $maxJoint = $value }
        }
    }
}
Assert "Every joint index is inside the joint list (max $maxJoint of $joints)" ($maxJoint -ge 0 -and $maxJoint -lt $joints)

Assert 'A second export refuses the folder that already holds the files' $(try { [void][DqixGltfExport]::Export($modelPath, $clipPath, $destination); $false } catch { $true })

[ordered]@{
    Status = 'passed'; Assertions = $checks.Count; Destination = $destination
    Model = (Split-Path -Leaf $modelPath); Clip = (Split-Path -Leaf $clipPath)
    Summary = $result.Summary; Checks = $checks.ToArray()
} | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding UTF8
"PASS: $($checks.Count) glTF export assertions. Evidence: $run"
