$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName WindowsBase
Add-Type -AssemblyName PresentationCore

$eye = [System.Numerics.Vector3]::new(-4.25, 3.5, 8.75)
$target = [System.Numerics.Vector3]::new(0.75, -1.25, 0.5)
$up = [System.Numerics.Vector3]::new(0, 1, 0)
$actualView = [System.Numerics.Matrix4x4]::CreateLookAt($eye, $target, $up)
$actualProjection = [System.Numerics.Matrix4x4]::CreatePerspectiveFieldOfView([float]([Math]::PI / 4), [float]1.7, [float]0.1, [float]10000)

$wpfEye = [System.Windows.Media.Media3D.Point3D]::new($eye.X, $eye.Y, $eye.Z)
$wpfTarget = [System.Windows.Media.Media3D.Point3D]::new($target.X, $target.Y, $target.Z)
$forward = $wpfTarget - $wpfEye
$forward.Normalize()
$right = [System.Windows.Media.Media3D.Vector3D]::CrossProduct($forward, [System.Windows.Media.Media3D.Vector3D]::new(0, 1, 0))
$right.Normalize()
$wpfUp = [System.Windows.Media.Media3D.Vector3D]::CrossProduct($right, $forward)
$wpfUp.Normalize()
$wpfView = [System.Windows.Media.Media3D.Matrix3D]::new(
    $right.X, $wpfUp.X, -$forward.X, 0,
    $right.Y, $wpfUp.Y, -$forward.Y, 0,
    $right.Z, $wpfUp.Z, -$forward.Z, 0,
    -[System.Windows.Media.Media3D.Vector3D]::DotProduct([System.Windows.Media.Media3D.Vector3D]$wpfEye, $right),
    -[System.Windows.Media.Media3D.Vector3D]::DotProduct([System.Windows.Media.Media3D.Vector3D]$wpfEye, $wpfUp),
    [System.Windows.Media.Media3D.Vector3D]::DotProduct([System.Windows.Media.Media3D.Vector3D]$wpfEye, $forward), 1)

$tanHalf = [Math]::Tan(45 * [Math]::PI / 360)
$xScale = 1 / (1.7 * $tanHalf)
$yScale = 1 / $tanHalf
$zScale = 10000 / (0.1 - 10000)
$zOffset = (0.1 * 10000) / (0.1 - 10000)
$wpfProjection = [System.Windows.Media.Media3D.Matrix3D]::new(
    $xScale, 0, 0, 0,
    0, $yScale, 0, 0,
    0, 0, $zScale, -1,
    0, 0, $zOffset, 0)

function Get-ComparableValues($matrix) {
    return @(
        $matrix.M11, $matrix.M12, $matrix.M13, $matrix.M14,
        $matrix.M21, $matrix.M22, $matrix.M23, $matrix.M24,
        $matrix.M31, $matrix.M32, $matrix.M33, $matrix.M34,
        $matrix.OffsetX, $matrix.OffsetY, $matrix.OffsetZ, $matrix.M44)
}

function Get-NumericsValues($matrix) {
    return @(
        $matrix.M11, $matrix.M12, $matrix.M13, $matrix.M14,
        $matrix.M21, $matrix.M22, $matrix.M23, $matrix.M24,
        $matrix.M31, $matrix.M32, $matrix.M33, $matrix.M34,
        $matrix.M41, $matrix.M42, $matrix.M43, $matrix.M44)
}

$tolerance = 0.00002
$maxViewDifference = 0.0
$maxProjectionDifference = 0.0
$viewOld = Get-ComparableValues $wpfView
$viewNew = Get-NumericsValues $actualView
$projectionOld = Get-ComparableValues $wpfProjection
$projectionNew = Get-NumericsValues $actualProjection

for ($index = 0; $index -lt 16; $index++) {
    $viewDifference = [Math]::Abs([double]$viewOld[$index] - [double]$viewNew[$index])
    $projectionDifference = [Math]::Abs([double]$projectionOld[$index] - [double]$projectionNew[$index])
    $maxViewDifference = [Math]::Max($maxViewDifference, $viewDifference)
    $maxProjectionDifference = [Math]::Max($maxProjectionDifference, $projectionDifference)
    if ($viewDifference -gt $tolerance) { throw "View matrix element $index differs by $viewDifference (tolerance $tolerance)." }
    if ($projectionDifference -gt $tolerance) { throw "Projection matrix element $index differs by $projectionDifference (tolerance $tolerance)." }
}

$maximum = [Math]::Max($maxViewDifference, $maxProjectionDifference)
Write-Output ("CAMERA-MATH|assertions=32|viewMaxAbs={0:R}|projectionMaxAbs={1:R}|maxAbs={2:R}|tolerance={3:R}" -f $maxViewDifference, $maxProjectionDifference, $maximum, $tolerance)
