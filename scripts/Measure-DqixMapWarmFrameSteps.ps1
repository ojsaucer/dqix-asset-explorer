[CmdletBinding()]
param(
    [string]$CheckpointPath='C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f\checkpoint\viewer-checkpoint.json',
    [string]$ScratchRoot='J:\dqix-agent2-gpu-frame-profile',
    [string]$OutJson='J:\dqix-agent2-gpu-frame-profile\warm-frame-steps.json'
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Run with powershell.exe -STA.'}
. (Join-Path $PSScriptRoot '..\ci\Invoke-DqixExclusive.ps1')
$measurementLock=Enter-DqixExclusive -Name 'benchmark' -Operation 'F02 warm-frame step measurement'
Add-Type -AssemblyName System.Windows.Forms
. "$PSScriptRoot\Initialize-DqixSymbolsHelpers.ps1"
$oldBackend=[Environment]::GetEnvironmentVariable('DQIX_RENDER_BACKEND','Process')
$checkpoint=Get-Content -LiteralPath $CheckpointPath -Raw -Encoding UTF8|ConvertFrom-Json
$sourceWorkspace=[string]$checkpoint.DataWorkspace
$sourceMap=Join-Path $sourceWorkspace 'UNPACKED\data\data\map'
$mapRoot=Join-Path $ScratchRoot 'UNPACKED\data\data\map'
$startupCache=Join-Path $ScratchRoot ('startup-cache-'+[Guid]::NewGuid().ToString('N'))
$modelCache=Join-Path $ScratchRoot ('VIEWER_USER_DATA\warm-frame-'+[Guid]::NewGuid().ToString('N'))
$copiedMap=$false;$cacheCreated=$false;$panel=$null;$form=$null
function Pump([scriptblock]$Ready,[string]$Label,[int]$Seconds=180){$watch=[Diagnostics.Stopwatch]::StartNew();while($true){[Windows.Forms.Application]::DoEvents();if(& $Ready){return};if($watch.Elapsed.TotalSeconds -gt $Seconds){throw "Timed out waiting for $Label"};Start-Sleep -Milliseconds 15}}
try{
    [void][IO.Directory]::CreateDirectory($ScratchRoot)
    if(-not (Test-Path -LiteralPath $mapRoot -PathType Container)){
        [void][IO.Directory]::CreateDirectory((Split-Path -Parent $mapRoot))
        Copy-Item -LiteralPath $sourceMap -Destination $mapRoot -Recurse
        $copiedMap=$true
    }
    [Environment]::SetEnvironmentVariable('DQIX_RENDER_BACKEND','opengl','Process')
    $startup=& "$PSScriptRoot\Initialize-DqixViewerStartup.ps1" -CheckpointPath $CheckpointPath -CacheDirectory $startupCache -ProgressState ([hashtable]::Synchronized(@{Phase='';Notice=''})) -CancellationToken ([Threading.CancellationToken]::None)
    $options=$startup.Library.ModelOptions
    $options.Workspace=$ScratchRoot
    if(-not [DqixViewerStartup]::PrivateWorkspaceFolder($modelCache)){throw "Cannot establish private scratch cache permissions: $modelCache"}
    $cacheCreated=$true;$options.CacheDirectory=$modelCache
    $form=[Windows.Forms.Form]::new();$form.StartPosition=[Windows.Forms.FormStartPosition]::Manual;$form.Location=[Drawing.Point]::new(-20000,-20000);$form.Size=[Drawing.Size]::new(1300,740);$form.ShowInTaskbar=$false
    $panel=[DqixMapViewPanel]::new($options,[DqixAreaScenes]::MapFolder($ScratchRoot));$panel.Dock=[Windows.Forms.DockStyle]::Fill;$form.Controls.Add($panel);$form.Show();[Windows.Forms.Application]::DoEvents()
    $before=$panel.RenderCount;$panel.SelectMap('F02')|Out-Null;Pump {$panel.Ready -and $panel.RenderCount -gt $before} 'first F02 draw'
    $before=$panel.RenderCount;$watch=[Diagnostics.Stopwatch]::StartNew();$panel.FitView();Pump {$panel.RenderCount -gt $before} 'one warm F02 frame';$watch.Stop()
    $viewportField=[DqixMapViewPanel].GetField('gpuViewport',[Reflection.BindingFlags]'Instance,NonPublic');$viewport=$viewportField.GetValue($panel)
    $result=[ordered]@{
        Timestamp=(Get-Date).ToString('o');MachineBusy=$true;Map='F02';WindowRequested='1300x740';ClientSize=('{0}x{1}' -f $form.ClientSize.Width,$form.ClientSize.Height);WarmEndToEndMs=[Math]::Round($watch.Elapsed.TotalMilliseconds,3);PanelFrameMs=[Math]::Round($panel.LastRenderFrameMilliseconds,3)
        Steps=[ordered]@{
            SceneEvaluationMs=[Math]::Round($panel.LastSceneEvaluationMilliseconds,3)
            SceneBuildMs=[Math]::Round([double]$viewport.LastSceneBuildMilliseconds,3)
            SceneUpdateMs=[Math]::Round([double]$viewport.LastSceneUpdateMilliseconds,3)
            TextureUploadMs=[Math]::Round([double]$viewport.LastTextureUploadMilliseconds,3)
            GeometryUploadMs=[Math]::Round([double]$viewport.LastGeometryUploadMilliseconds,3)
            ContextCreateMs=[Math]::Round([double]$viewport.LastContextCreateMilliseconds,3)
            ShaderCompileLinkMs=[Math]::Round([double]$viewport.LastShaderCompileLinkMilliseconds,3)
            FrameSetupMs=[Math]::Round([double]$viewport.LastFrameSetupMilliseconds,3)
            DrawMs=[Math]::Round([double]$viewport.LastDrawMilliseconds,3)
            ReadbackMs=[Math]::Round([double]$viewport.LastReadbackMilliseconds,3)
            ReadbackCopyMs=[Math]::Round([double]$viewport.LastReadbackCopyMilliseconds,3)
            PixelCopyMs=[Math]::Round([double]$viewport.LastGpuPixelCopyMilliseconds,3)
            BitmapConversionMs=[Math]::Round($panel.LastBitmapConversionMilliseconds,3)
            UiDispatchMs=[Math]::Round($panel.LastUiDispatchMilliseconds,3)
        }
        BackendStatus=$panel.LastRenderBackendStatus;ScratchRoot=$ScratchRoot;CopiedMapArchiveCount=@(Get-ChildItem -LiteralPath $mapRoot -File).Count
    }
    $json=$result|ConvertTo-Json -Depth 6
    if($OutJson){$parent=Split-Path -Parent $OutJson;[void][IO.Directory]::CreateDirectory($parent);[IO.File]::WriteAllText($OutJson,$json,(New-Object System.Text.UTF8Encoding($false)))}
    Write-Output $json
}finally{
    if($form){$form.Close()};if($panel){$panel.Dispose()};if($form){$form.Dispose()}
    [Environment]::SetEnvironmentVariable('DQIX_RENDER_BACKEND',$oldBackend,'Process')
    if($cacheCreated -and [IO.Directory]::Exists($modelCache)){try{[IO.Directory]::Delete($modelCache,$true)}catch{}}
    if([IO.Directory]::Exists($startupCache)){try{[IO.Directory]::Delete($startupCache,$true)}catch{}}
    Exit-DqixExclusive -Lease $measurementLock
}
