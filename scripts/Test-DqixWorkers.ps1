<#
.SYNOPSIS
Checks that the expensive operations run on a worker and that a cancel stops them without leaving
half-written output.
.DESCRIPTION
Rom-free test. Builds a small catalog tree from files this test writes, then drives the real controls:
the catalog walk stops when it is cancelled, the async catalog load leaves the list unchanged when
stopped, the gameplay export throws and removes its folder when it is cancelled, and the panel's own
Cancel stops its worker. A scriptblock cannot run on a worker thread, so this suite drives the cancel
through the code that the window itself calls, not through a scriptblock handed to the worker.
#>
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if (!$TestRoot) { $TestRoot = Join-Path $env:LOCALAPPDATA ('Temp\opencode\work-' + [Guid]::NewGuid().ToString('N').Substring(0, 6)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)
if ($null -eq ('DqixWorker' -as [type])) { . (Join-Path $PSScriptRoot 'CompileAll2.ps1') }
Add-Type -AssemblyName System.Windows.Forms

$checks = [Collections.Generic.List[object]]::new()
function Assert([string]$Name, [bool]$Value) { $checks.Add([pscustomobject]@{ Test = $Name; Passed = $Value }); if (!$Value) { throw "FAIL: $Name" } }
function Refused([string]$Name, [scriptblock]$Action, [string]$Pattern) {
    $message = $null
    try { & $Action | Out-Null } catch {
        $message = $_.Exception.Message
        if ($_.Exception.InnerException) { $message = $message + ' ' + $_.Exception.InnerException.Message }
    }
    Assert $Name ($null -ne $message)
    if ($Pattern) { Assert ($Name + ' says why') ($message -match $Pattern) }
}
# Pumps the window's messages the way a running window does, so a worker can report during the wait.
function PumpUntil([scriptblock]$Done, [int]$Milliseconds) {
    $until = [DateTime]::UtcNow.AddMilliseconds($Milliseconds)
    while (!(& $Done) -and [DateTime]::UtcNow -lt $until) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 10 }
    return (& $Done)
}

$tree = Join-Path $run 'tree'
[void][IO.Directory]::CreateDirectory($tree)
for ($i = 0; $i -lt 600; $i++) { [IO.File]::WriteAllText((Join-Path $tree ('f' + $i + '.bin')), 'x') }

# 1. The walk finds everything, and a cancelled walk returns nothing.
$all = [DqixCatalogLoad]::Build($tree, $null)
Assert 'the walk finds every file' ($all.Count -eq 600)
$counted = 0
$cancelledWalk = $null
try { [void][DqixCatalogLoad]::Build($tree, { $script:counted++; return $script:counted -ge 2 }) }
catch { $cancelledWalk = $_.Exception.Message }
Assert 'a cancelled walk throws instead of returning a short list' ($null -ne $cancelledWalk)
Refused 'a walk cancelled at once throws' { [DqixCatalogLoad]::Build($tree, { return $true }) }

# 2. The panel's async load runs on a worker and shows the same rows the sync load shows.
$browser = [DqixAllFilesBrowser]::new()
$browser.LoadFromRootAsync($tree)
Assert 'the async load reports itself busy' ($browser.LoadIsBusy)
Assert 'the async load finishes' (PumpUntil { !$browser.LoadIsBusy } 20000)
Assert 'the async load shows every row' ($browser.CatalogCount -eq 600)
Assert 'the async load leaves the cancel button off' (-not $browser.LoadIsBusy)

# 3. A cancel before the walk ends leaves the list as it was.
$browser2 = [DqixAllFilesBrowser]::new()
$browser2.LoadFromRootAsync($tree)
$browser2.CancelLoad()
Assert 'the cancelled load stops' (PumpUntil { !$browser2.LoadIsBusy } 20000)
Assert 'a cancelled load shows no new rows' ($browser2.CatalogCount -eq 0)
Assert 'a cancelled load says the list is unchanged' ($browser2.StatusText -match 'unchanged')

# 4. A cancelled export throws and removes its folder; a finished export delivers its three files
# plus one basket manifest, and the manifest must name exactly those files.
function New-Rows {
    $rows = [Collections.Generic.List[DqixGameplayRow]]::new()
    for ($i = 0; $i -lt 50; $i++) {
        $row = [DqixGameplayRow]::new()
        $row.Table = 'probe/str_probe.bin'; $row.Instruction = $i; $row.Opcode = 100; $row.Parameter = 0
        $row.ParameterMeaning = [DqixGameplayData]::MeaningProved; $row.ByteOffset = $i * 4; $row.StringIndex = $i
        $row.TextEncoding = 'ASCII'; $row.Text = 'name ' + $i; $row.Evidence = 'string start; ASCII (proven)'
        $rows.Add($row)
    }
    return ,$rows
}
$rows = New-Rows
$cancelledFolder = Join-Path $run 'cancelled'
Refused 'a cancelled export throws' { [DqixGameplayData]::Export($rows, $cancelledFolder, 'gameplay', { return $true }) }
Assert 'a cancelled export leaves no folder' (-not (Test-Path -LiteralPath $cancelledFolder))
$finishedFolder = Join-Path $run 'finished'
[void][DqixGameplayData]::Export($rows, $finishedFolder, 'gameplay')
$delivered = @('gameplay.csv', 'gameplay.json', 'gameplay.schema.md')
foreach ($name in $delivered) {
    Assert ("a finished export delivers $name") (Test-Path -LiteralPath (Join-Path $finishedFolder $name) -PathType Leaf)
}
$entries = @(Get-ChildItem -LiteralPath $finishedFolder -Force | Sort-Object Name)
Assert 'a finished export holds the delivered files plus one manifest' ($entries.Count -eq 4)
Assert 'the finished folder holds exactly one basket manifest' (@($entries | Where-Object Name -eq 'basket.json').Count -eq 1)
$manifest = Get-Content -LiteralPath (Join-Path $finishedFolder 'basket.json') -Raw | ConvertFrom-Json
Assert 'the manifest names itself as a basket' ($manifest.Kind -eq 'dqix-export-basket')
Assert 'the manifest names its own destination' ($manifest.Destination -ceq $finishedFolder)
$named = @($manifest.Files | ForEach-Object { [string]$_.Name })
Assert 'the basket names exactly the three delivered files' ($named.Count -eq 3 -and ((@($named | Sort-Object) -join '|') -ceq (@($delivered | Sort-Object) -join '|')))
foreach ($name in $named) {
    $path = Join-Path $finishedFolder $name
    Assert ("the basket names a delivered file that holds bytes: $name") ((Test-Path -LiteralPath $path -PathType Leaf) -and ((Get-Item -LiteralPath $path).Length -gt 0))
}
Assert 'the basket names no file twice' (@($named | Sort-Object -Unique).Count -eq $named.Count)
Assert 'no file sits in the folder that the basket does not name' (@($entries | Where-Object { $_.Name -ne 'basket.json' -and $named -notcontains $_.Name }).Count -eq 0)
$unpinned = @($manifest.Files | Where-Object {
    $file = Join-Path $finishedFolder $_.Name
    ($null -eq $_.Bytes) -or ($null -eq $_.SHA256) -or
    ([long]$_.Bytes -ne (Get-Item -LiteralPath $file).Length) -or
    (-not [string]::Equals([string]$_.SHA256, (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash, [StringComparison]::OrdinalIgnoreCase))
})
Assert 'the basket pins every named file by its byte length and SHA256' ($manifest.SchemaVersion -eq 2 -and $unpinned.Count -eq 0)
$state = [DqixExportRules+DqixExportBasket]::Inspect($finishedFolder)
Assert 'the basket reader calls the delivered folder complete' ($state.Complete -and @($state.Files).Count -eq 3 -and @($state.Missing).Count -eq 0)

# 5. The panel's own cancel stops its worker and removes the folder it made. The row set is large
# enough that the export cannot finish before the cancel lands, so the check is about the cancel and
# not about how fast this machine writes fifty rows.
$grid = [DqixGameplayGrid]::new()
$grid.ShowRows($rows, 400)
Assert 'the grid shows the rows it was given' ($grid.RowCount -eq 50)
$many = [Collections.Generic.List[DqixGameplayRow]]::new()
for ($i = 0; $i -lt 20000; $i++) { $many.Add($rows[$i % $rows.Count]) }
$grid.ShowRows($many, 400)
Assert 'the grid takes the large row set' ($grid.RowCount -eq 400)
$grid.ShowRows($many, 0)
Assert 'the grid shows the full large row set for the export' ($grid.RowCount -eq 20000)
$panelFolder = Join-Path $run 'panel-export'
$grid.ExportAsync($panelFolder, 'gameplay')
Assert 'the export starts on a worker' ($grid.Worker.IsBusy)
$grid.CancelWork()
Assert 'the panel worker stops when cancelled' (PumpUntil { !$grid.Worker.IsBusy } 20000)
Assert 'the cancelled panel export leaves no folder' (-not (Test-Path -LiteralPath $panelFolder))

# 6. The Animations page fills a large clip list in timer batches and reads the selected clip and
# preview off the UI thread (QA Q4-3P-03: adding 4,400 rows in one UI step froze the window for
# seconds and the bar showed Not Responding). The probe sends WM_NULL from another thread with a
# 400 ms timeout while the list fills; an old-style one-step fill misses it.
if (-not ('DqixAnimUiProbe' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
public static class DqixAnimUiProbe
{
    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
    static Thread thread; static volatile bool stop; static IntPtr handle; static int misses; static long maxWaitMs; static int samples;
    public static void Start(IntPtr hwnd) { handle = hwnd; misses = 0; maxWaitMs = 0; samples = 0; stop = false; thread = new Thread(Run); thread.IsBackground = true; thread.Start(); }
    static void Run()
    {
        while (!stop)
        {
            IntPtr result; Stopwatch watch = Stopwatch.StartNew();
            IntPtr ok = SendMessageTimeout(handle, 0, IntPtr.Zero, IntPtr.Zero, 2, 400, out result);
            watch.Stop(); samples++;
            if (watch.ElapsedMilliseconds > maxWaitMs) maxWaitMs = watch.ElapsedMilliseconds;
            if (ok == IntPtr.Zero) misses++;
            Thread.Sleep(50);
        }
    }
    public static string Stop() { stop = true; if (thread != null) thread.Join(3000); return "misses=" + misses + " maxWaitMs=" + maxWaitMs + " samples=" + samples; }
    public static int Misses { get { return misses; } }
    public static long MaxWaitMs { get { return maxWaitMs; } }
}
'@
}
$animRoot = Join-Path $run 'anim-tree'
$clipDir = Join-Path $animRoot 'UNPACKED\clips'
[void][IO.Directory]::CreateDirectory($clipDir)
for ($i = 0; $i -lt 3000; $i++) { [IO.File]::WriteAllBytes((Join-Path $clipDir ('clip{0:0000}.nsbta' -f $i)), [byte[]]@()) }
$animForm = New-Object Windows.Forms.Form
$animForm.Size = New-Object Drawing.Size(900, 600)
$animForm.StartPosition = 'Manual'; $animForm.Location = New-Object Drawing.Point(-4000, -4000)
$animPage = New-Object Dqix.Working.AnimationsPage
$animPage.Dock = 'Fill'
$animForm.Controls.Add($animPage)
$animForm.Show()
[Windows.Forms.Application]::DoEvents()
$animPage.SetWorkspace($animRoot)
$animList = $animPage.Controls.Find('AnimationList', $true)[0]
$detailsLabel = $animPage.GetType().GetField('details', [Reflection.BindingFlags]'Instance,NonPublic').GetValue($animPage)
$previewStatus = $animPage.GetType().GetField('previewStatus', [Reflection.BindingFlags]'Instance,NonPublic').GetValue($animPage)
[DqixAnimUiProbe]::Start($animForm.Handle)
$animPage.EnsureLoaded()
$filled = PumpUntil { $animList.Items.Count -eq 3000 } 30000
$readSettled = PumpUntil { $detailsLabel.Text -notmatch 'Reading the clip on a worker' -and $previewStatus.Text -notmatch 'Reading the clip on a worker' } 10000
$probeResult = [DqixAnimUiProbe]::Stop()
$misses = [DqixAnimUiProbe]::Misses
$rowTotal = $animList.Items.Count
$detailsText = $detailsLabel.Text; $previewText = $previewStatus.Text
$animForm.Close(); $animForm.Dispose()
if ($misses -ne 0) { Write-Host ("  animations responsibility probe: " + $probeResult) }
Assert 'the animations scan fills all 3,000 rows' ($filled -and $rowTotal -eq 3000)
Assert 'the animations list fill never made the window miss a 400 ms responsiveness probe' ($misses -eq 0)
if (-not ($readSettled -and $detailsText -match 'Not readable: Clip size limit')) { Write-Host ("  animations details settled={0} details='{1}' previewStatus='{2}'" -f $readSettled,$detailsText,$previewText) }
Assert 'the first clip is read off the UI thread and its refusal lands in the details box' ($readSettled -and $detailsText -match 'Not readable: Clip size limit')
Assert 'the preview status lands after the background read' ($previewText -match 'Preview refused: Clip size limit')

Write-Host ("PASS: {0} worker checks (walk, async load, cancel, clean export, animations fill)." -f $checks.Count)
