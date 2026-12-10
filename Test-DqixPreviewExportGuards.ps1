[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
Add-Type -Path @("$PSScriptRoot\DqixExportRules.cs","$PSScriptRoot\DqixViewerStartup.cs","$PSScriptRoot\DqixPreviewExport.cs","$PSScriptRoot\DqixAnimatedExport.cs") -ReferencedAssemblies @('System.Drawing','System.Core',[Management.Automation.PSObject].Assembly.Location)
$run=Join-Path $env:TEMP ('opencode\dqix-preview-guards-'+[guid]::NewGuid().ToString('N'))
$protected=Join-Path $run 'protected';$child=Join-Path $protected 'child';[void][IO.Directory]::CreateDirectory($child)
$alias=Join-Path $run 'alias';$null=New-Item -ItemType Junction -Path $alias -Target $protected
$checks=0
function Reject([scriptblock]$Action,[string]$Pattern){$message='';try{& $Action|Out-Null}catch{$message=$_.Exception.ToString()};if($message -notmatch $Pattern){throw "Expected '$Pattern', got '$message'."};$script:checks++}
$roots=[string[]]@($protected)
Reject {[DqixPreviewExport]::ValidateDestination($protected,$roots)} 'protected'
Reject {[DqixPreviewExport]::ValidateDestination($child,$roots)} 'protected'
Reject {[DqixPreviewExport]::ValidateDestination($run,$roots)} 'protected'
Reject {[DqixPreviewExport]::ValidateDestination((Join-Path $alias 'child'),$roots)} 'Reparse'
Reject {[DqixPreviewExport]::ValidateDestination((Join-Path $alias 'child'),[string[]]@())} 'Reparse'
$recipe=[DqixPreviewExport+StillRecipe]::new();$recipe.Section='synthetic';$recipe.Width=1;$recipe.Height=1
$capture=[Func[Drawing.Bitmap]]{throw 'Capture must not execute for an unsafe destination.'}
Reject {[DqixPreviewExport]::ExportStill($recipe,$capture,(Join-Path $alias 'child'),$roots)} 'Reparse'
$animated=[DqixAnimatedExport+AnimatedRecipe]::new();$animated.Width=1;$animated.Height=1;$animated.FrameCount=1
$frames=[Func[int,Drawing.Bitmap]]{param($i) throw 'Capture must not execute for an unsafe destination.'}
Reject {[DqixAnimatedExport]::ExportGif($animated,$frames,(Join-Path $alias 'child'),$roots)} 'Reparse'
if (@(Get-ChildItem -LiteralPath $child -Force).Count -ne 0){throw 'Rejected export wrote into protected output.'}
$checks++
Write-Output "PASS: $checks PNG/GIF protected-path checks. Synthetic fixtures retained: $run"
