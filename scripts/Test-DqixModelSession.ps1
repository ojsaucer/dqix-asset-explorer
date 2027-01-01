[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
Add-Type -Path (Join-Path $repo 'src\DqixModelSession\DqixModelPreviewSession.cs') -ReferencedAssemblies System.Core
$script:checks = 0
function Assert([string]$Name, [bool]$Value) {
    if (-not $Value) { throw "FAIL: $Name" }
    $script:checks++
    Write-Host "PASS: $Name"
}

$session = [Dqix.ModelSession.DqixModelPreviewSession]::new()
$loads = [Collections.Generic.List[object]]::new()
$session.add_ModelLoadRequested([Action[Dqix.ModelSession.DqixModelLoadRequest]]{ param($request) $loads.Add($request) })
$session.BeginIndexLoad()
$script:readyCalls = 0
$session.WhenIndexReady([Action]{ $script:readyCalls++; $session.RequestModel('warm-cache-context') | Out-Null })
Assert 'warm index has not published readiness while loading' (-not $session.IndexReady -and $loads.Count -eq 0)
$session.CompleteIndexLoad($true)
Assert 'warm index publishes only after completion' ($session.IndexReady -and $readyCalls -eq 1)
Assert 'queued selection emits one model load request' ($loads.Count -eq 1 -and $loads[0].ContextId -ceq 'warm-cache-context')

$request = $loads[0]
$scene = [Dqix.ModelSession.DqixModelSessionScene]::new()
$scene.ContextId = 'synthetic-model'; $scene.BoundsCenter = [Dqix.ModelSession.DqixModelSessionVector3]::new(1,2,3); $scene.BoundsRadius = 4; $scene.PartCount = 1
$session.CompleteModelLoad($request.ContextId, $request.Generation, $scene)
Assert 'synthetic scene is accepted by the session' ([Object]::ReferenceEquals($session.Scene, $scene))
Assert 'synthetic scene retains bounds and part count' ($session.Scene.BoundsCenter.X -eq 1 -and $session.Scene.BoundsRadius -eq 4 -and $session.Scene.PartCount -eq 1)
$session.Camera.Orbit(0.2, 0.1)
$beforeReset = $session.Camera.Yaw
$session.ResetCamera(16.0 / 9.0, 0.5)
Assert 'reset restores the supplied canonical camera state' ($session.Camera.Yaw -eq 0.5 -and $session.Camera.Pitch -eq 0.15 -and $session.Camera.Yaw -ne $beforeReset)
$session.Fit([Dqix.ModelSession.DqixModelSessionVector3]::new(1,2,3), 4, 4.0 / 3.0)
Assert 'fit uses supplied aspect ratio' ([Math]::Abs($session.Camera.LastFitAspect - (4.0 / 3.0)) -lt 1e-12)
$session.ProjectionMode = [Dqix.ModelSession.DqixModelProjectionMode]::Orthographic
$session.OrthographicSize = 8
Assert 'projection and orthographic size are session state' ($session.ProjectionMode -eq [Dqix.ModelSession.DqixModelProjectionMode]::Orthographic -and $session.OrthographicSize -eq 8)
$options = $session.RasterOptions.CreateFrameOptions(320,200)
Assert 'raster settings create renderer options' ($options.Width -eq 320 -and $options.Height -eq 200 -and $options.BackgroundR -eq 28)
Assert 'ready synthetic model requests render' ($session.DecideRender($true) -eq [Dqix.ModelSession.DqixModelRenderDecision]::Render)
$session.MarkFrameRendered()
Assert 'render decision idles after frame is consumed' ($session.DecideRender($true) -eq [Dqix.ModelSession.DqixModelRenderDecision]::Idle)
$invalidRejected = $false
try { $session.OrthographicSize = 0 } catch [ArgumentOutOfRangeException] { $invalidRejected = $true }
Assert 'invalid projection input is refused' $invalidRejected
Assert 'session assembly has no WinForms reference' (@([Dqix.ModelSession.DqixModelPreviewSession].Assembly.GetReferencedAssemblies() | Where-Object Name -eq 'System.Windows.Forms').Count -eq 0)

$browserSource = [IO.File]::ReadAllText((Join-Path $repo 'src\DqixDesktop\Models\DqixModelPreview.cs'))
$hostSource = [IO.File]::ReadAllText((Join-Path $repo 'src\DqixAvalonia\Views\MonsterWorkflowNativeHost.cs'))
Assert 'index readiness is not published on the worker' ($browserSource -notmatch 'if\s*\(request\s*==\s*version\)\s*\{\s*index\s*=\s*ready')
$publication = [regex]::Match($browserSource, 'index\s*=\s*ready;\s*session\.CompleteIndexLoad\(true\);.*?IndexReadyChanged\(\);', [Text.RegularExpressions.RegexOptions]::Singleline)
Assert 'index readiness and notification share UI completion' $publication.Success
Assert 'selection uses a ready index or starts an idle index load' ($hostSource -match 'if\s*\(_modelBrowser\.IndexReady\)\s*SelectPendingModel\(\);\s*else if\s*\(!_modelBrowser\.IndexFailed\s*&&\s*!_modelBrowser\.IsBusy\)\s*_modelBrowser\.StartIndex\(\);')
Write-Host "Model session tests passed: $checks checks."
