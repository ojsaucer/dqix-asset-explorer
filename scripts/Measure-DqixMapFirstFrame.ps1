[CmdletBinding()]
param(
    [ValidateSet('software','opengl')][string]$Backend='opengl',
    [string]$CheckpointPath='C:\Users\johnn\Desktop\v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f\checkpoint\viewer-checkpoint.json',
    [string]$MapId='F02',
    [int]$WindowWidth=1920,
    [int]$WindowHeight=1080,
    [string]$ScratchRoot='J:\dqix-agent2-viewport-map-2026-12-30\measurements',
    [string]$OutJson='',
    [double]$LockTimeoutSeconds=900
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Run with powershell.exe -STA.'}
. (Join-Path $PSScriptRoot '..\ci\Invoke-DqixExclusive.ps1')
$measurementLock=Enter-DqixExclusive -Name 'benchmark' -Operation ($MapId + ' map first-frame measurement') -TimeoutSeconds $LockTimeoutSeconds
Add-Type -AssemblyName System.Windows.Forms
. "$PSScriptRoot\Initialize-DqixSymbolsHelpers.ps1"
$oldBackend=[Environment]::GetEnvironmentVariable('DQIX_RENDER_BACKEND','Process')
$checkpoint=Get-Content -LiteralPath $CheckpointPath -Raw -Encoding UTF8|ConvertFrom-Json
$workspace=[string]$checkpoint.DataWorkspace
$cacheRoot=Join-Path $workspace ('VIEWER_USER_DATA\map-first-frame-'+$MapId+'-'+[Guid]::NewGuid().ToString('N'))
$startupCache=Join-Path $ScratchRoot ('map-first-frame-startup-'+[Guid]::NewGuid().ToString('N'))
$panel=$null;$form=$null;$cacheCreated=$false
function Pump([scriptblock]$Ready,[string]$Label,[int]$Seconds=180){$watch=[Diagnostics.Stopwatch]::StartNew();while($true){[Windows.Forms.Application]::DoEvents();if($panel -and $panel.Failed){throw ("{0} failed: {1}" -f $Label,$panel.LastError)};if(& $Ready){return};if($watch.Elapsed.TotalSeconds -gt $Seconds){throw "Timed out waiting for $Label"};Start-Sleep -Milliseconds 15}}
try{
    [Environment]::SetEnvironmentVariable('DQIX_RENDER_BACKEND',$Backend,'Process')
    [void][IO.Directory]::CreateDirectory($ScratchRoot)
    $startup=& "$PSScriptRoot\Initialize-DqixViewerStartup.ps1" -CheckpointPath $CheckpointPath -CacheDirectory $startupCache -ProgressState ([hashtable]::Synchronized(@{Phase='';Notice=''})) -CancellationToken ([Threading.CancellationToken]::None)
    $options=$startup.Library.ModelOptions
    if(-not [DqixViewerStartup]::PrivateWorkspaceFolder($cacheRoot)){throw "Cannot establish private workspace cache permissions: $cacheRoot"}
    $cacheCreated=$true;$options.CacheDirectory=$cacheRoot
    $form=[Windows.Forms.Form]::new();$form.StartPosition=[Windows.Forms.FormStartPosition]::Manual;$form.Location=[Drawing.Point]::new(-20000,-20000);$form.Size=[Drawing.Size]::new($WindowWidth,$WindowHeight);$form.ShowInTaskbar=$false
    $panel=[DqixMapViewPanel]::new($options,[DqixAreaScenes]::MapFolder($workspace));$panel.Dock=[Windows.Forms.DockStyle]::Fill;$form.Controls.Add($panel);$form.Show();[Windows.Forms.Application]::DoEvents()
    $before=$panel.RenderCount;$totalWatch=[Diagnostics.Stopwatch]::StartNew();if(-not $panel.SelectMap($MapId)){throw "Could not select $MapId."};Pump {$panel.Ready -and $panel.RenderCount -gt $before} 'cold first map frame';$totalWatch.Stop()
    $firstTotal=$totalWatch.Elapsed.TotalMilliseconds;$firstLoad=[double]$panel.LoadMilliseconds;$firstFrame=[double]$panel.LastRenderFrameMilliseconds;$firstStatus=[string]$panel.LastRenderBackendStatus
    $context=0.0;$shader=0.0
    if($firstStatus -match 'context ([0-9.]+) ms; shader ([0-9.]+) ms'){$context=[double]::Parse($Matches[1],[Globalization.CultureInfo]::InvariantCulture);$shader=[double]::Parse($Matches[2],[Globalization.CultureInfo]::InvariantCulture)}
    $before=$panel.RenderCount;$warmWatch=[Diagnostics.Stopwatch]::StartNew();$panel.FitView();Pump {$panel.RenderCount -gt $before} 'warm map frame';$warmWatch.Stop()
    $result=[ordered]@{Timestamp=(Get-Date).ToString('o');Backend=$Backend;Map=$MapId;WindowRequested=('{0}x{1}' -f $WindowWidth,$WindowHeight);ClientSize=('{0}x{1}' -f $form.ClientSize.Width,$form.ClientSize.Height);Cold=[ordered]@{EndToEndMs=[Math]::Round($firstTotal,3);SceneLoadMs=[Math]::Round($firstLoad,3);RendererFrameMs=[Math]::Round($firstFrame,3);ContextCreateMs=[Math]::Round($context,3);ShaderCompileLinkMs=[Math]::Round($shader,3);Status=$firstStatus};Warm=[ordered]@{EndToEndMs=[Math]::Round($warmWatch.Elapsed.TotalMilliseconds,3);RendererFrameMs=[Math]::Round($panel.LastRenderFrameMilliseconds,3);SceneLoadMs=0.0;ContextCreateMs=0.0;ShaderCompileLinkMs=0.0}}
    $json=$result|ConvertTo-Json -Depth 5;if($OutJson){[IO.File]::WriteAllText($OutJson,$json,(New-Object System.Text.UTF8Encoding($false)))};Write-Output $json
}finally{
    if($form){$form.Close()};if($panel){$panel.Dispose()};if($form){$form.Dispose()}
    [Environment]::SetEnvironmentVariable('DQIX_RENDER_BACKEND',$oldBackend,'Process')
    if($cacheCreated -and [IO.Directory]::Exists($cacheRoot)){try{[IO.Directory]::Delete($cacheRoot,$true)}catch{}}
    if([IO.Directory]::Exists($startupCache)){try{[IO.Directory]::Delete($startupCache,$true)}catch{}}
    Exit-DqixExclusive -Lease $measurementLock
}
