[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run in a fresh powershell.exe -STA process.' }
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$cache = 'J:\dqix-rig-pointer-crash-2026-12-31\test-cache'
[void][IO.Directory]::CreateDirectory($cache)
$env:DQIX_COMPILE_CACHE = $cache
. (Join-Path $repo 'scripts\Initialize-DqixSymbolsHelpers.ps1')

$script:checks = 0
function Assert([bool]$condition, [string]$message) {
    if (!$condition) { throw "FAIL: $message" }
    $script:checks++
    Write-Host "PASS: $message"
}
function New-RigResult([int]$jointCount, [string]$name) {
    $mesh = [DqixModelMesh]::new()
    $mesh.ModelName = $name
    $mesh.InstanceWorld = [Windows.Media.Media3D.Matrix3D]::Identity
    $mesh.BindPositions = [Windows.Media.Media3D.Point3D[]]@()
    $mesh.InfluenceCount = [int[]]@()
    $mesh.JointParent = [int[]]::new($jointCount)
    $mesh.JointRestLocal = [Windows.Media.Media3D.Matrix3D[]]::new($jointCount)
    $mesh.JointStaticAbove = [Windows.Media.Media3D.Matrix3D[]]::new($jointCount)
    $mesh.JointInverseBind = [Windows.Media.Media3D.Matrix3D[]]::new($jointCount)
    for ($joint = 0; $joint -lt $jointCount; $joint++) {
        $mesh.JointParent[$joint] = if ($joint -eq 0) { -1 } else { $joint - 1 }
        $mesh.JointRestLocal[$joint] = [Windows.Media.Media3D.Matrix3D]::Identity
        $mesh.JointStaticAbove[$joint] = [Windows.Media.Media3D.Matrix3D]::Identity
        $mesh.JointInverseBind[$joint] = [Windows.Media.Media3D.Matrix3D]::Identity
    }
    $result = [DqixModelResult]::new()
    $result.Mesh = $mesh
    return $result
}

$options = [DqixModelOptions]::new()
$options.Workspace = $cache
$options.CacheDirectory = 'models'
$options.CodeDirectory = $repo
for ($identity = 0; $identity -lt 4; $identity++) { $options.CompiledIdentity.Add("rig-test-$identity", 'rom-free-test') }
$library = [DqixViewerLibrary]::new([Management.Automation.PSObject[]]@(), [Management.Automation.PSObject[]]@(), $cache, [string[]]@())
$library.ModelOptions = $options
$browser = $null
try {
    $large = New-RigResult 24 'large-rig'
    $small = New-RigResult 2 'small-rig'
    $largePositions = [DqixModelSkin]::JointWorldPositions($large.Mesh, -1, 0.0, $false)
    Assert ($largePositions.Length -eq 24) 'large rig provides exactly its own 24 joint positions'
    $smallPositions = [DqixModelSkin]::JointWorldPositions($small.Mesh, -1, 0.0, $false)

    $browser = [DqixModelBrowser]::new($library, $options)
    $emptyPick = $browser.SelectJointAt(0.5, 0.5, 500, 400, 14)
    Assert (!$emptyPick -and $browser.SelectedJointIndex -eq -1) 'viewport click with no loaded rig leaves no joint selected'
    $setter = [DqixModelBrowser].GetProperty('CurrentResult', [Reflection.BindingFlags]'Instance,Public,NonPublic').GetSetMethod($true)
    $setter.Invoke($browser, [object[]]@($small)) | Out-Null
    $flags = [Reflection.BindingFlags]'Instance,NonPublic'
    [DqixModelBrowser].GetField('center', $flags).SetValue($browser, [Windows.Media.Media3D.Point3D]::new(0, 0, 0))
    [DqixModelBrowser].GetField('distance', $flags).SetValue($browser, 10.0)
    [DqixModelBrowser].GetField('radius', $flags).SetValue($browser, 1.0)
    $browser.SetExternalRenderSize(500, 400)

    $picked = $browser.SelectJointAt(0.5, 0.5, 500, 400, 14)
    Assert ($picked -and $browser.SelectedJointIndex -eq 0) 'normal viewport hit selects the current rig joint after a larger rig was visited'
    Assert ($smallPositions.Length -eq 2) 'smaller rig does not expose stale positions from the larger rig pose buffer'
    $missed = $browser.SelectJointAt(0, 0, 500, 400, 14)
    Assert (!$missed -and $browser.SelectedJointIndex -eq -1) 'pointer release with no joint under it clears joint selection'

    # The Avalonia mouse-up path delegates its viewport hit to this exact picker.
    $hostSource = [IO.File]::ReadAllText((Join-Path $repo 'src\DqixAvalonia\Views\MonsterWorkflowNativeHost.cs'))
    Assert ($hostSource.Contains('_modelBrowser.SelectJointAt(position.X / _viewport.Bounds.Width')) 'Avalonia pointer release is wired to the guarded production picker'
    Write-Host "RESULT: $script:checks rig pointer bounds checks passed."
}
finally {
    if ($null -ne $browser) { $browser.Dispose() }
}
