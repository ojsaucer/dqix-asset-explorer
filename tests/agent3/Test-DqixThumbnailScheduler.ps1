<# .SYNOPSIS
Headless contract test for the shared thumbnail scheduler (Phase 4).

.DESCRIPTION
Runs in a fresh STA Windows PowerShell 5.1 process. Uses a fake generator probe and
synthetic contexts only; no ROM, converter or prepared workspace is needed. Covers:
five-level priority order and FIFO within one level, deduplication by full thumbnail
identity with several subscribers on one job, reprioritization, cache-first hits and
CacheOnly misses, unavailable records and fingerprint retry, cancellation without a
failure sentinel, pause/resume, ClearQueued, bounded-queue drop order, graceful
shutdown with a bounded wait, worker defaults/configuration, and the shared host lease.

Run with:
  powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests\agent3\Test-DqixThumbnailScheduler.ps1
#>
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Run in a fresh powershell.exe -STA process.'}
Add-Type -AssemblyName System.Drawing
$root=Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
. (Join-Path $root 'scripts\DqixTestOutput.ps1')
$run=New-DqixTestRun 'ts'
trap { $failure=$_; Clear-DqixTestRun -Path $run -Quiet; throw $failure }
[IO.Directory]::CreateDirectory($run)|Out-Null
if (!('DqixThumbnailScheduler' -as [type])) {
    if ([String]::IsNullOrWhiteSpace($env:DQIX_COMPILE_CACHE)) {
        $env:DQIX_COMPILE_CACHE=Join-Path ([IO.Path]::GetTempPath()) 'dqix-agent3-compile-cache'
    }
    & (Join-Path $root 'scripts\CompileAll2.ps1') 6>$null
}
if (!('DqixThumbnailScheduler' -as [type])) { throw 'Helper assembly did not load DqixThumbnailScheduler.' }
$helperAsm=[DqixThumbnailScheduler].Assembly.Location
if ([String]::IsNullOrWhiteSpace($helperAsm)) { throw 'Compile cache DLL path is required to reference the helper types.' }
Add-Type -ReferencedAssemblies @('System.Drawing','System.Core',$helperAsm) -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Threading;
public sealed class SchedProbeGenerator : IDqixThumbnailGenerator {
    public static readonly object Gate = new object();
    public static readonly List<string> Calls = new List<string>();
    public static readonly List<string> StartOrder = new List<string>();
    public static readonly List<string> Completed = new List<string>();
    public static ManualResetEventSlim Release = new ManualResetEventSlim(false);
    public static string FailFor = "";
    public static string BlankFor = "";
    public static string OCEFor = "";
    public static bool BlockAll;
    public static bool IgnoreCancellation;
    public static bool FailFastAll;
    public static int Active, MaxActive, StartedCount, CancelledCount;
    public static ThreadPriority PrioritySeen = ThreadPriority.Normal;
    public string Name { get { return "probe"; } }
    public string Version { get { return "probe-1"; } }
    public static void Reset() {
        lock (Gate) { Calls.Clear(); StartOrder.Clear(); Completed.Clear(); Active = 0; MaxActive = 0; StartedCount = 0; CancelledCount = 0; }
        FailFor = ""; BlankFor = ""; OCEFor = ""; BlockAll = false; IgnoreCancellation = false; FailFastAll = false;
        PrioritySeen = ThreadPriority.Normal;
        Release = new ManualResetEventSlim(false);
    }
    public static void Open() { Release.Set(); }
    public DqixThumbnailGenerateResult GenerateMaster(DqixThumbnailRequest request, CancellationToken token) {
        string id = request.Context != null ? request.Context.Id : request.Identity.ContextId;
        lock (Gate) {
            Calls.Add(id); StartOrder.Add(id); StartedCount++;
            Active++; if (Active > MaxActive) MaxActive = Active;
            PrioritySeen = Thread.CurrentThread.Priority;
        }
        try {
            if (id == OCEFor) throw new OperationCanceledException(token);
            if (BlockAll && (!FailFastAll || id.StartsWith("blocker"))) {
                while (!Release.IsSet) {
                    if (!IgnoreCancellation) token.ThrowIfCancellationRequested();
                    Thread.Sleep(2);
                }
            }
            token.ThrowIfCancellationRequested();
            if (id == FailFor || FailFastAll) {
                DqixThumbnailGenerateResult failed = new DqixThumbnailGenerateResult();
                failed.Success = false; failed.FailureReason = "EmptyGeometry"; failed.FailureDetail = "probe failure";
                failed.Generator = DqixThumbnailGeneratorKind.Converter;
                failed.FallbackReason = DqixThumbnailFallbackReason.ConverterFailed;
                return failed;
            }
            if (id.StartsWith("slow")) Thread.Sleep(15);
            Bitmap image = new Bitmap(256, 256, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(image)) {
                if (id == BlankFor) g.Clear(Color.FromArgb(255, 28, 32, 42));
                else { int r = (id.Length * 37) % 200 + 20; g.Clear(Color.FromArgb(255, r, 60, 90)); }
            }
            DqixThumbnailGenerateResult result = new DqixThumbnailGenerateResult();
            result.Success = true; result.Visible = id != BlankFor; result.Image = image;
            result.Generator = DqixThumbnailGeneratorKind.Converter; result.GeneratorVersion = "probe-1";
            result.FallbackReason = DqixThumbnailFallbackReason.NativeDisabled; result.FallbackDetail = "probe";
            result.ResolvedPose = new DqixThumbnailResolvedPose(); result.ResolvedPose.PoseKind = "rest";
            result.ElapsedMs = 1;
            lock (Gate) { Completed.Add(id); }
            return result;
        }
        catch (OperationCanceledException) {
            Interlocked.Increment(ref CancelledCount);
            throw;
        }
        finally {
            lock (Gate) { Active--; }
        }
    }
    public static string[] CallSnapshot() { lock (Gate) { return Calls.ToArray(); } }
    public static string[] StartSnapshot() { lock (Gate) { return StartOrder.ToArray(); } }
}
public sealed class SchedResultLog {
    public readonly List<DqixThumbnailResult> Results = new List<DqixThumbnailResult>();
    public Action<DqixThumbnailResult> Handler() { return Add; }
    void Add(DqixThumbnailResult result) { lock (Results) Results.Add(result); }
    public int Count { get { lock (Results) return Results.Count; } }
    public DqixThumbnailResult Find(string requestId) {
        lock (Results) { for (int i = 0; i < Results.Count; i++) if (Results[i].RequestId == requestId) return Results[i]; }
        return null;
    }
}
'@
$checks=[Collections.Generic.List[object]]::new()
function Assert([string]$Name,[bool]$Condition){
    if(!$Condition){throw "FAIL: $Name"}
    $checks.Add([pscustomobject]@{Name=$Name;Passed=$true})
}
$gen=[SchedProbeGenerator]::new()
$open=[Collections.Generic.List[object]]::new()
$logs=[Collections.Generic.List[object]]::new()
function New-Sched([string]$Name,[int]$Workers){
    $ws=Join-Path $run $Name
    [IO.Directory]::CreateDirectory($ws)|Out-Null
    $cache=[DqixThumbnailCache]::new($ws)
    $sched=[DqixThumbnailScheduler]::new($gen,$cache,$Workers)
    $o=[pscustomobject]@{Scheduler=$sched;Cache=$cache;Workspace=$ws}
    [void]$open.Add($o)
    return $o
}
function Close-Sched($o){
    try{$o.Scheduler.Dispose()}catch{}
    try{[void]$o.Scheduler.WaitForShutdown(3000)}catch{}
    try{$o.Cache.Dispose()}catch{}
    [void]$open.Remove($o)
}
function New-Log(){
    $l=[SchedResultLog]::new()
    [void]$logs.Add($l)
    return $l
}
function New-Context([string]$Id,[string]$SourceSha='',[string]$NativeSha=''){
    if(!$SourceSha){$SourceSha='a'*64}
    if(!$NativeSha){$NativeSha='b'*64}
    $c=[DqixModelContext]::new()
    $c.Id=$Id;$c.OriginalId=$Id;$c.Source=('fixture/' + $Id + '.nsbmd')
    $c.SourceSHA256=$SourceSha;$c.NativeSHA256=$NativeSha
    return $c
}
function Send-Request($Sched,$Log,[string]$RequestId,$Context,[DqixThumbnailPriority]$Priority,[int]$Width=44,[int]$Height=44,[bool]$CacheOnly=$false){
    $r=[DqixThumbnailRequest]::new()
    $r.RequestId=$RequestId;$r.Context=$Context
    $r.Identity=[DqixThumbnailIdentity]::Display($Context,$null,$null,$Width,$Height)
    $r.Priority=$Priority;$r.CacheOnly=$CacheOnly;$r.Completed=$Log.Handler()
    $Sched.Request($r)
}
function Display-Identity($Context,[int]$Width=44,[int]$Height=44){
    return [DqixThumbnailIdentity]::Display($Context,$null,$null,$Width,$Height)
}
function Wait-Idle($Sched,[int]$TimeoutMs=8000){
    if(-not $Sched.WaitForIdle($TimeoutMs)){ return $false }
    Start-Sleep -Milliseconds 40
    return $Sched.WaitForIdle(2000)
}
function Wait-Result($Log,[string]$RequestId,[int]$TimeoutMs=4000){
    $clock=[Diagnostics.Stopwatch]::StartNew()
    while($clock.ElapsedMilliseconds -lt $TimeoutMs){
        if($Log.Find($RequestId) -ne $null){ return $true }
        Start-Sleep -Milliseconds 5
    }
    return ($Log.Find($RequestId) -ne $null)
}
function Wait-Count($Log,[int]$Count,[int]$TimeoutMs=8000){
    $clock=[Diagnostics.Stopwatch]::StartNew()
    while($clock.ElapsedMilliseconds -lt $TimeoutMs){
        if($Log.Count -ge $Count){ return $true }
        Start-Sleep -Milliseconds 5
    }
    return ($Log.Count -ge $Count)
}
try{
    # --- Worker defaults, configuration and clamping ---
    [SchedProbeGenerator]::Reset()
    $expectedDefault=[Math]::Min(4,[Environment]::ProcessorCount)
    Assert 'Default worker count is four (or the CPU count when lower) and the queue bound is 512' ([DqixThumbnailScheduler]::DefaultMaxWorkers -eq 4 -and $expectedDefault -ge 1 -and $expectedDefault -le 4 -and [DqixThumbnailScheduler]::MaxQueued -eq 512)
    $oldWorkers=$env:DQIX_THUMBNAIL_WORKERS
    try{
        $env:DQIX_THUMBNAIL_WORKERS='6';$configured6=[DqixThumbnailScheduler]::ConfiguredMaxWorkers()
        $env:DQIX_THUMBNAIL_WORKERS='bogus';$configuredBogus=[DqixThumbnailScheduler]::ConfiguredMaxWorkers()
        $env:DQIX_THUMBNAIL_WORKERS='99';$configuredHigh=[DqixThumbnailScheduler]::ConfiguredMaxWorkers()
        $env:DQIX_THUMBNAIL_WORKERS='0';$configuredZero=[DqixThumbnailScheduler]::ConfiguredMaxWorkers()
        $env:DQIX_THUMBNAIL_WORKERS='2';$configuredLow=[DqixThumbnailScheduler]::ConfiguredMaxWorkers()
    }finally{$env:DQIX_THUMBNAIL_WORKERS=$oldWorkers}
    Assert 'DQIX_THUMBNAIL_WORKERS overrides the default and invalid values fall back to the default' ($configured6 -eq 6 -and $configuredBogus -eq $expectedDefault -and $configuredHigh -eq $expectedDefault -and $configuredZero -eq $expectedDefault -and $configuredLow -eq 2)
    $s=New-Sched 'defaults' 0
    $six=New-Sched 'six' 6
    $clamped=New-Sched 'clamped' 99
    Assert 'Scheduler clamps workers to 1..8 and defaults to the measured default' ($s.Scheduler.MaxWorkers -eq $expectedDefault -and $six.Scheduler.MaxWorkers -eq 6 -and $clamped.Scheduler.MaxWorkers -eq 8)
    $log=New-Log
    Send-Request $s.Scheduler $log 'r-default' (New-Context 'default-one') ([DqixThumbnailPriority]::Background)
    Assert 'Default scheduler drains one request without a UI message loop' ((Wait-Idle $s.Scheduler) -and $log.Find('r-default') -ne $null -and $log.Find('r-default').Status -eq [DqixThumbnailStatus]::Ready -and $s.Scheduler.WaitForIdle(0))
    Assert 'Worker threads run below normal priority' ([SchedProbeGenerator]::PrioritySeen -eq [Threading.ThreadPriority]::BelowNormal)
    Close-Sched $s;Close-Sched $six;Close-Sched $clamped

    # --- Five-level priority order and FIFO inside one level ---
    [SchedProbeGenerator]::Reset()
    $o=New-Sched 'priority' 1
    $sched=$o.Scheduler
    $sched.Pause()
    $log=New-Log
    $ctx=@{}
    foreach($id in @('b1','b2','b0','p1','p0','v1','v2','s1','i1','i0')){ $ctx[$id]=New-Context $id }
    Send-Request $sched $log 'r-b1' $ctx['b1'] ([DqixThumbnailPriority]::Background)
    Send-Request $sched $log 'r-p1' $ctx['p1'] ([DqixThumbnailPriority]::Prefetch)
    Send-Request $sched $log 'r-b2' $ctx['b2'] ([DqixThumbnailPriority]::Background)
    Send-Request $sched $log 'r-i1' $ctx['i1'] ([DqixThumbnailPriority]::Idle)
    Send-Request $sched $log 'r-v1' $ctx['v1'] ([DqixThumbnailPriority]::Visible)
    Send-Request $sched $log 'r-s1' $ctx['s1'] ([DqixThumbnailPriority]::Selected)
    Send-Request $sched $log 'r-i0' $ctx['i0'] ([DqixThumbnailPriority]::Idle)
    Send-Request $sched $log 'r-v2' $ctx['v2'] ([DqixThumbnailPriority]::Visible)
    Send-Request $sched $log 'r-p0' $ctx['p0'] ([DqixThumbnailPriority]::Prefetch)
    Send-Request $sched $log 'r-b0' $ctx['b0'] ([DqixThumbnailPriority]::Background)
    Assert 'Paused scheduler queues requests without starting a worker' ($sched.QueuedCount -eq 10 -and $sched.IsPaused -and [SchedProbeGenerator]::StartedCount -eq 0 -and -not $sched.WaitForIdle(0))
    $sched.Resume()
    $drained=Wait-Idle $sched
    $calls=[SchedProbeGenerator]::CallSnapshot()
    $expected=@('s1','v1','v2','p1','p0','b1','b2','b0','i1','i0')
    Assert 'Priority order is Selected, Visible, Prefetch, Background, Idle with FIFO per level' ($drained -and $log.Count -eq 10 -and ($calls -join ',') -eq ($expected -join ',') -and $sched.MaxWorkers -eq 1)

    # --- Reprioritize queued requests (scroll/navigation) ---
    [SchedProbeGenerator]::Reset()
    $o=New-Sched 'reprio' 1
    $sched=$o.Scheduler
    $sched.Pause()
    $log=New-Log
    Send-Request $sched $log 'r-b1' (New-Context 'b1') ([DqixThumbnailPriority]::Background)
    Send-Request $sched $log 'r-b2' (New-Context 'b2') ([DqixThumbnailPriority]::Background)
    Send-Request $sched $log 'r-v1' (New-Context 'v1') ([DqixThumbnailPriority]::Visible)
    Send-Request $sched $log 'r-i1' (New-Context 'i1') ([DqixThumbnailPriority]::Idle)
    $sched.Reprioritize('r-b2',[DqixThumbnailPriority]::Selected)
    $sched.Reprioritize('r-i1',[DqixThumbnailPriority]::Visible)
    $sched.Resume()
    $drained=Wait-Idle $sched
    $calls=[SchedProbeGenerator]::CallSnapshot()
    Assert 'Reprioritized requests run ahead of lower levels in their new order' ($drained -and $log.Count -eq 4 -and ($calls -join ',') -eq 'b2,v1,i1,b1')
    Close-Sched $o

    # --- Deduplication by identity, multi-subscriber sharing and cache-first ---
    [SchedProbeGenerator]::Reset()
    $o=New-Sched 'coalesce' 1
    $sched=$o.Scheduler;$cache=$o.Cache
    $sched.Pause()
    $shared=New-Context 'shared'
    $log=New-Log
    Send-Request $sched $log 'r-list' $shared ([DqixThumbnailPriority]::Visible) 44 44
    Send-Request $sched $log 'r-grid' $shared ([DqixThumbnailPriority]::Visible) 112 102
    $subReq=[DqixThumbnailRequest]::new()
    $subReq.RequestId='r-master';$subReq.Context=$shared
    $subReq.Identity=[DqixThumbnailIdentity]::Master($shared,$null,$null)
    $subReq.Priority=[DqixThumbnailPriority]::Prefetch
    $sub=$sched.Subscribe($subReq)
    $changes=New-Log
    $sub.add_Changed($changes.Handler())
    $sched.Resume()
    $okWait=Wait-Count $log 2
    $clock=[Diagnostics.Stopwatch]::StartNew()
    while($sub.Result -eq $null -and $clock.ElapsedMilliseconds -lt 4000){ Start-Sleep -Milliseconds 5 }
    $drained=Wait-Idle $sched
    $calls=[SchedProbeGenerator]::CallSnapshot()
    $listResult=$log.Find('r-list');$gridResult=$log.Find('r-grid')
    Assert 'One generator job serves several viewers and display sizes with the same identity' ($okWait -and $drained -and $calls.Length -eq 1 -and $calls[0] -eq 'shared' -and $sub.Result -ne $null -and $changes.Count -eq 1)
    Assert 'Each subscriber gets its own correctly sized bitmap from the shared master' ($listResult.Status -eq [DqixThumbnailStatus]::Ready -and $gridResult.Status -eq [DqixThumbnailStatus]::Ready -and $sub.Result.Status -eq [DqixThumbnailStatus]::Ready -and $listResult.Image.Width -eq 44 -and $listResult.Image.Height -eq 44 -and $gridResult.Image.Width -eq 112 -and $gridResult.Image.Height -eq 102 -and $sub.Result.Image.Width -eq 256 -and $sub.Result.Image.Height -eq 256 -and -not [object]::ReferenceEquals($listResult.Image,$gridResult.Image) -and -not $listResult.FromMasterCache -and $gridResult.ResizedFromMaster -and -not $sub.Result.ResizedFromMaster)
    $logWarm=New-Log
    Send-Request $sched $logWarm 'r-warm' $shared ([DqixThumbnailPriority]::Selected) 44 44
    Send-Request $sched $logWarm 'r-warm-grid' $shared ([DqixThumbnailPriority]::Selected) 120 90
    $cold=New-Context 'cold'
    Send-Request $sched $logWarm 'r-cacheonly-miss' $cold ([DqixThumbnailPriority]::Selected) 44 44 $true
    Send-Request $sched $logWarm 'r-cacheonly-hit' $shared ([DqixThumbnailPriority]::Selected) 44 44 $true
    $warmWait=Wait-Count $logWarm 4
    $drained=Wait-Idle $sched
    $warm=$logWarm.Find('r-warm');$warmGrid=$logWarm.Find('r-warm-grid')
    $miss=$logWarm.Find('r-cacheonly-miss');$hit=$logWarm.Find('r-cacheonly-hit')
    $calls=[SchedProbeGenerator]::CallSnapshot()
    Assert 'Warm display sizes and CacheOnly hits come from the shared cache without a worker' ($warmWait -and $drained -and $calls.Length -eq 1 -and $warm.Status -eq [DqixThumbnailStatus]::Ready -and $warm.FromMasterCache -and $warm.ResizedFromMaster -and $warm.Image.Width -eq 44 -and $warmGrid.Status -eq [DqixThumbnailStatus]::Ready -and $warmGrid.FromMasterCache -and $warmGrid.Image.Width -eq 120 -and $warmGrid.Image.Height -eq 90 -and $hit.Status -eq [DqixThumbnailStatus]::Ready -and $hit.FromMasterCache)
    Assert 'CacheOnly miss returns Miss without starting a generation job' ($miss.Status -eq [DqixThumbnailStatus]::Miss -and $miss.CacheHit -eq [DqixThumbnailCacheHit]::Miss -and $miss.Image -eq $null)
    $masterIdentity=[DqixThumbnailIdentity]::Master($shared,$null,$null)
    $lookup=$cache.Lookup($masterIdentity,[Threading.CancellationToken]::None)
    Assert 'The completed job is stored once as a 256x256 master in the shared cache' ($lookup.Found -and $lookup.Image.Width -eq 256 -and $lookup.Image.Height -eq 256 -and $cache.MasterCount -eq 1 -and ($lookup.Hit -eq [DqixThumbnailCacheHit]::MemoryMaster -or $lookup.Hit -eq [DqixThumbnailCacheHit]::DiskMaster))
    if($lookup.Image -ne $null){$lookup.Image.Dispose()}
    if($sub.Result -ne $null -and $sub.Result.Image -ne $null){$sub.Result.Image.Dispose()}
    $sub.Dispose()
    Close-Sched $o

    # --- Previously blank cached thumbnail retries once under the new sampling rule ---
    [SchedProbeGenerator]::Reset()
    $o=New-Sched 'blankretry' 1
    $sched=$o.Scheduler;$cache=$o.Cache
    $retryCtx=New-Context 'blankretry'
    [SchedProbeGenerator]::BlankFor='blankretry'
    $blankLog=New-Log
    Send-Request $sched $blankLog 'r-blank-new' $retryCtx ([DqixThumbnailPriority]::Selected)
    $blankWait=Wait-Count $blankLog 1
    $drained=Wait-Idle $sched
    $blankResult=$blankLog.Find('r-blank-new')
    $storeField=$cache.Store.GetType().GetField('entries',[Reflection.BindingFlags]'Instance,NonPublic')
    $entries=$storeField.GetValue($cache.Store)
    $masterKey=[DqixThumbnailIdentity]::Master($retryCtx,$null,$null).MasterKey
    $newEntry=$entries[$masterKey]
    Assert 'A blank master records the current sampling version and marks itself not visible' ($blankWait -and $drained -and $blankResult.Status -eq [DqixThumbnailStatus]::Ready -and $newEntry -ne $null -and (-not $newEntry.Visible) -and $newEntry.SamplingVersion -eq [DqixThumbnailMasterStore]::SamplingRuleVersion)
    [SchedProbeGenerator]::BlankFor=''
    $sameLog=New-Log
    Send-Request $sched $sameLog 'r-blank-same' $retryCtx ([DqixThumbnailPriority]::Selected)
    $sameWait=Wait-Count $sameLog 1
    $drained=Wait-Idle $sched
    $sameResult=$sameLog.Find('r-blank-same')
    $calls=[SchedProbeGenerator]::CallSnapshot()
    Assert 'A blank master stored under the current sampling rule is served from cache without a re-render' ($sameWait -and $drained -and $calls.Length -eq 1 -and $sameResult.Status -eq [DqixThumbnailStatus]::Ready -and $sameResult.FromMasterCache)
    $entry=$entries[$masterKey]
    $entry.SamplingVersion=0
    $retryLog=New-Log
    Send-Request $sched $retryLog 'r-blank-retry' $retryCtx ([DqixThumbnailPriority]::Selected)
    $retryWait=Wait-Count $retryLog 1
    $drained=Wait-Idle $sched
    $retryResult=$retryLog.Find('r-blank-retry')
    $calls=[SchedProbeGenerator]::CallSnapshot()
    $newEntry=$entries[$masterKey]
    Assert 'A blank master from an older sampling version is a cache miss and regenerates once' ($retryWait -and $drained -and $calls.Length -eq 2 -and $retryResult.Status -eq [DqixThumbnailStatus]::Ready -and (-not $retryResult.FromMasterCache) -and $newEntry.Visible -and $newEntry.SamplingVersion -eq [DqixThumbnailMasterStore]::SamplingRuleVersion)
    $visibleLog=New-Log
    Send-Request $sched $visibleLog 'r-blank-visible' $retryCtx ([DqixThumbnailPriority]::Selected) 120 90
    $visWait=Wait-Count $visibleLog 1
    $drained=Wait-Idle $sched
    $visResult=$visibleLog.Find('r-blank-visible')
    $calls=[SchedProbeGenerator]::CallSnapshot()
    Assert 'The regenerated visible master stays cached for later display sizes' ($visWait -and $drained -and $calls.Length -eq 2 -and $visResult.Status -eq [DqixThumbnailStatus]::Ready -and $visResult.FromMasterCache -and $visResult.ResizedFromMaster)
    Close-Sched $o

    # --- Display fit: release framing, aspect preservation and no edge halo ---
    $fitDisplay=[DqixThumbnailCache].Assembly.GetType('DqixThumbnailBitmapTools').GetMethod('FitDisplay',[Reflection.BindingFlags]'Public,NonPublic,Static')
    if($fitDisplay -eq $null){ throw 'DqixThumbnailBitmapTools.FitDisplay was not found.' }
    function New-FitMaster([int]$X,[int]$Y,[int]$W,[int]$H){
        $bmp=[Drawing.Bitmap]::new(256,256,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $g=[Drawing.Graphics]::FromImage($bmp)
        $g.Clear([Drawing.Color]::FromArgb(255,28,32,42))
        $brush=[Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(255,220,80,60))
        try{ $g.FillRectangle($brush,$X,$Y,$W,$H) } finally { $brush.Dispose();$g.Dispose() }
        return $bmp
    }
    function Measure-Fit([Drawing.Bitmap]$Bmp){
        $minX=$Bmp.Width;$minY=$Bmp.Height;$maxX=-1;$maxY=-1;$n=0;$blend=0
        for($y=0;$y -lt $Bmp.Height;$y++){
            for($x=0;$x -lt $Bmp.Width;$x++){
                $c=$Bmp.GetPixel($x,$y)
                if($c.R -eq 28 -and $c.G -eq 32 -and $c.B -eq 42){ continue }
                $n++; if($c.R -ne 220 -or $c.G -ne 80 -or $c.B -ne 60){ $blend++ }
                if($x -lt $minX){$minX=$x}; if($x -gt $maxX){$maxX=$x}
                if($y -lt $minY){$minY=$y}; if($y -gt $maxY){$maxY=$y}
            }
        }
        return [pscustomobject]@{ Count=$n; Blend=$blend; MinX=$minX; MinY=$minY; MaxX=$maxX; MaxY=$maxY; W=($maxX-$minX+1); H=($maxY-$minY+1) }
    }
    $tallMaster=New-FitMaster 100 18 56 220
    $wideMaster=New-FitMaster 14 98 228 60
    try{
        $tallOut=[Drawing.Bitmap]$fitDisplay.Invoke($null,@($tallMaster,102,94))
        $wideOut=[Drawing.Bitmap]$fitDisplay.Invoke($null,@($wideMaster,102,94))
        try{
            $tm=Measure-Fit $tallOut
            $wm=Measure-Fit $wideOut
            $tallAspect=[Math]::Abs(($tm.W/[double]$tm.H) - (56.0/220.0))
            Assert 'Real cache fit keeps a height-limited master aspect ratio with hard nearest edges' ($tallOut.Width -eq 102 -and $tallOut.Height -eq 94 -and $tm.Blend -eq 0 -and $tm.Count -eq ($tm.W*$tm.H) -and $tm.H -ge 79 -and $tm.H -le 82 -and $tallAspect -lt 0.02)
            $wideAspect=[Math]::Abs(($wm.W/[double]$wm.H) - (228.0/60.0))
            Assert 'Real cache fit fills the release width axis for a width-limited master instead of shrinking to fit height' ($wm.Blend -eq 0 -and $wm.Count -eq ($wm.W*$wm.H) -and $wm.W -ge 89 -and $wm.W -le 92 -and $wm.H -ge 23 -and $wm.H -le 25 -and $wideAspect -lt 0.25)
            $tcx=($tm.MinX+$tm.MaxX)/2.0;$tcy=($tm.MinY+$tm.MaxY)/2.0;$wcx=($wm.MinX+$wm.MaxX)/2.0;$wcy=($wm.MinY+$wm.MaxY)/2.0
            Assert 'Real cache fit centres the model at the requested size on the canonical background' ([Math]::Abs($tcx-51) -le 1 -and [Math]::Abs($tcy-47) -le 1 -and [Math]::Abs($wcx-51) -le 1 -and [Math]::Abs($wcy-47) -le 1 -and $tallOut.GetPixel(0,0).ToArgb() -eq [Drawing.Color]::FromArgb(255,28,32,42).ToArgb() -and $wideOut.GetPixel(0,0).ToArgb() -eq [Drawing.Color]::FromArgb(255,28,32,42).ToArgb())
        } finally { $tallOut.Dispose();$wideOut.Dispose() }
    } finally { $tallMaster.Dispose();$wideMaster.Dispose() }
    $lineMaster=New-FitMaster 127 23 2 213
    $dotMaster=New-FitMaster 125 151 1 1
    try{
        $lineOut=[Drawing.Bitmap]$fitDisplay.Invoke($null,@($lineMaster,102,94))
        $dotOut=[Drawing.Bitmap]$fitDisplay.Invoke($null,@($dotMaster,102,94))
        try{
            $lm=Measure-Fit $lineOut
            $dm=Measure-Fit $dotOut
            Assert 'Real cache fit keeps a two-pixel master line visible with its exact colour and span' ($lineOut.Width -eq 102 -and $lineOut.Height -eq 94 -and $lm.Count -gt 0 -and $lm.Blend -eq 0 -and $lm.W -ge 1 -and $lm.W -le 3 -and $lm.H -ge 75 -and $lm.H -le 83)
            Assert 'Real cache fit keeps a one-pixel master visible with its exact colour' ($dotOut.Width -eq 102 -and $dotOut.Height -eq 94 -and $dm.Count -ge 1 -and $dm.Count -le 4 -and $dm.Blend -eq 0)
        } finally { $lineOut.Dispose();$dotOut.Dispose() }
    } finally { $lineMaster.Dispose();$dotMaster.Dispose() }

    # --- Cancellation: queued, shared in-flight, and no failure sentinel ---
    [SchedProbeGenerator]::Reset()
    $o=New-Sched 'cancel' 1
    $sched=$o.Scheduler;$cache=$o.Cache
    $sched.Pause()
    $log=New-Log
    $qctx=New-Context 'q-one'
    Send-Request $sched $log 'r-q1' $qctx ([DqixThumbnailPriority]::Background)
    Send-Request $sched $log 'r-q2' (New-Context 'q-two') ([DqixThumbnailPriority]::Background)
    $sched.Cancel('r-q1')
    $sched.Resume()
    $drained=Wait-Idle $sched
    $calls=[SchedProbeGenerator]::CallSnapshot()
    Assert 'Cancelling a queued request removes it before a worker starts it' ($drained -and ($calls -join ',') -eq 'q-two' -and $log.Find('r-q1') -eq $null -and $log.Find('r-q2') -ne $null)
    Close-Sched $o

    [SchedProbeGenerator]::Reset()
    $o=New-Sched 'cancel-flight' 1
    $sched=$o.Scheduler;$cache=$o.Cache
    [SchedProbeGenerator]::BlockAll=$true
    $log=New-Log
    $blocked=New-Context 'blocked'
    Send-Request $sched $log 'r-block-list' $blocked ([DqixThumbnailPriority]::Visible) 44 44
    Send-Request $sched $log 'r-block-grid' $blocked ([DqixThumbnailPriority]::Visible) 100 80
    $clock=[Diagnostics.Stopwatch]::StartNew()
    while([SchedProbeGenerator]::StartedCount -lt 1 -and $clock.ElapsedMilliseconds -lt 4000){ Start-Sleep -Milliseconds 5 }
    $sched.Cancel('r-block-list')
    Start-Sleep -Milliseconds 120
    $stillRunning=([SchedProbeGenerator]::Active -eq 1 -and [SchedProbeGenerator]::CancelledCount -eq 0)
    Assert 'Cancelling one subscriber keeps the shared in-flight job alive for the other' ($stillRunning -and $sched.ActiveWorkers -eq 1)
    $sched.Cancel('r-block-grid')
    $drained=Wait-Idle $sched
    [string]$reason=''
    $unavailable=$cache.IsUnavailable((Display-Identity $blocked),[ref]$reason)
    Assert 'Cancelling the last subscriber cancels the in-flight token and records no failure' ($drained -and [SchedProbeGenerator]::CancelledCount -ge 1 -and -not $unavailable -and $cache.MasterCount -eq 0 -and $log.Find('r-block-list') -eq $null -and $log.Find('r-block-grid') -eq $null)
    [SchedProbeGenerator]::BlockAll=$false
    Send-Request $sched $log 'r-block-retry' $blocked ([DqixThumbnailPriority]::Selected)
    $retried=Wait-Result $log 'r-block-retry'
    $drained=Wait-Idle $sched
    Assert 'A cancelled identity can be requested again and completes normally' ($retried -and $drained -and $log.Find('r-block-retry').Status -eq [DqixThumbnailStatus]::Ready -and $cache.MasterCount -eq 1)
    Close-Sched $o

    # --- Failures become unavailable records and retry only when the fingerprint changes ---
    [SchedProbeGenerator]::Reset()
    $o=New-Sched 'fail' 1
    $sched=$o.Scheduler;$cache=$o.Cache
    [SchedProbeGenerator]::FailFor='bad'
    $bad=New-Context 'bad'
    $log=New-Log
    Send-Request $sched $log 'r-bad' $bad ([DqixThumbnailPriority]::Visible)
    $waitBad=Wait-Result $log 'r-bad'
    $drained=Wait-Idle $sched
    [string]$reason=''
    $badResult=$log.Find('r-bad')
    $recorded=$cache.IsUnavailable((Display-Identity $bad),[ref]$reason)
    Assert 'A failed generation returns Unavailable and records a fingerprinted failure sentinel' ($waitBad -and $drained -and $badResult.Status -eq [DqixThumbnailStatus]::Unavailable -and $badResult.UnavailableReason -eq 'EmptyGeometry' -and $recorded -and $reason -eq 'EmptyGeometry' -and [SchedProbeGenerator]::CallSnapshot().Length -eq 1)
    Send-Request $sched $log 'r-bad-again' $bad ([DqixThumbnailPriority]::Visible)
    $waitAgain=Wait-Result $log 'r-bad-again'
    $again=$log.Find('r-bad-again')
    Assert 'A repeated request for the same failed fingerprint is served from the sentinel without a worker' ($waitAgain -and $again.Status -eq [DqixThumbnailStatus]::Unavailable -and $again.FromMasterCache -and [SchedProbeGenerator]::CallSnapshot().Length -eq 1)
    [SchedProbeGenerator]::FailFor=''
    $badChanged=New-Context 'bad' ('c'*64)
    Send-Request $sched $log 'r-bad-changed' $badChanged ([DqixThumbnailPriority]::Visible)
    $waitChanged=Wait-Result $log 'r-bad-changed'
    $drained=Wait-Idle $sched
    Assert 'A changed dependency fingerprint retries generation instead of reusing the sentinel' ($waitChanged -and $drained -and $log.Find('r-bad-changed').Status -eq [DqixThumbnailStatus]::Ready -and [SchedProbeGenerator]::CallSnapshot().Length -eq 2)
    [SchedProbeGenerator]::OCEFor='oce'
    $oce=New-Context 'oce'
    Send-Request $sched $log 'r-oce' $oce ([DqixThumbnailPriority]::Visible)
    $waitOce=Wait-Result $log 'r-oce'
    $drained=Wait-Idle $sched
    $oceResult=$log.Find('r-oce')
    [string]$oceReason=''
    $oceUnavailable=$cache.IsUnavailable((Display-Identity $oce),[ref]$oceReason)
    Assert 'Generator cancellation returns Cancelled and never marks the identity unavailable' ($waitOce -and $drained -and $oceResult.Status -eq [DqixThumbnailStatus]::Cancelled -and -not $oceUnavailable -and [SchedProbeGenerator]::CancelledCount -ge 1)
    [SchedProbeGenerator]::OCEFor=''
    Send-Request $sched $log 'r-oce-retry' $oce ([DqixThumbnailPriority]::Visible)
    $waitOceRetry=Wait-Result $log 'r-oce-retry'
    $drained=Wait-Idle $sched
    Assert 'A cancelled identity completes on the next request' ($waitOceRetry -and $drained -and $log.Find('r-oce-retry').Status -eq [DqixThumbnailStatus]::Ready)
    Close-Sched $o

    # --- ClearQueued drops queued work without touching the in-flight job ---
    [SchedProbeGenerator]::Reset()
    $o=New-Sched 'clear' 1
    $sched=$o.Scheduler;$cache=$o.Cache
    [SchedProbeGenerator]::BlockAll=$true
    $log=New-Log
    Send-Request $sched $log 'r-run' (New-Context 'run-one') ([DqixThumbnailPriority]::Selected)
    $clock=[Diagnostics.Stopwatch]::StartNew()
    while([SchedProbeGenerator]::StartedCount -lt 1 -and $clock.ElapsedMilliseconds -lt 4000){ Start-Sleep -Milliseconds 5 }
    Send-Request $sched $log 'r-clear1' (New-Context 'clear-one') ([DqixThumbnailPriority]::Background)
    Send-Request $sched $log 'r-clear2' (New-Context 'clear-two') ([DqixThumbnailPriority]::Visible)
    $sched.ClearQueued()
    $dropped1=Wait-Result $log 'r-clear1'
    $dropped2=Wait-Result $log 'r-clear2'
    Assert 'ClearQueued cancels queued requests immediately but leaves the running job alone' ($sched.QueuedCount -eq 0 -and $dropped1 -and $dropped2 -and $log.Find('r-clear1').Status -eq [DqixThumbnailStatus]::Cancelled -and $log.Find('r-clear2').Status -eq [DqixThumbnailStatus]::Cancelled -and [SchedProbeGenerator]::Active -eq 1 -and $sched.ActiveWorkers -eq 1)
    [SchedProbeGenerator]::Open()
    $ran=Wait-Result $log 'r-run'
    $drained=Wait-Idle $sched
    $calls=[SchedProbeGenerator]::CallSnapshot()
    Assert 'The in-flight job completes after ClearQueued and dropped jobs never run' ($ran -and $drained -and ($calls -join ',') -eq 'run-one' -and $log.Find('r-run').Status -eq [DqixThumbnailStatus]::Ready)
    Close-Sched $o

    # --- Bounded queue: drop oldest Idle, Background, Prefetch, Visible; never Selected/in-flight ---
    [SchedProbeGenerator]::Reset()
    $o=New-Sched 'bounded' 1
    $sched=$o.Scheduler
    [SchedProbeGenerator]::BlockAll=$true
    [SchedProbeGenerator]::FailFastAll=$true
    $bigLog=New-Log
    Send-Request $sched $bigLog 'r-blocker' (New-Context 'blocker') ([DqixThumbnailPriority]::Selected)
    $clock=[Diagnostics.Stopwatch]::StartNew()
    while([SchedProbeGenerator]::StartedCount -lt 1 -and $clock.ElapsedMilliseconds -lt 4000){ Start-Sleep -Milliseconds 5 }
    $firstIds=@('i0','i1','i2');$bgIds=@('b0','b1','b2');$pfIds=@('p0','p1','p2');$visIds=@('v0','v1','v2');$selIds=@('s0','s1','s2')
    foreach($id in $firstIds){ Send-Request $sched $bigLog ('r-' + $id) (New-Context $id) ([DqixThumbnailPriority]::Idle) }
    foreach($id in $bgIds){ Send-Request $sched $bigLog ('r-' + $id) (New-Context $id) ([DqixThumbnailPriority]::Background) }
    foreach($id in $pfIds){ Send-Request $sched $bigLog ('r-' + $id) (New-Context $id) ([DqixThumbnailPriority]::Prefetch) }
    foreach($id in $visIds){ Send-Request $sched $bigLog ('r-' + $id) (New-Context $id) ([DqixThumbnailPriority]::Visible) }
    foreach($id in $selIds){ Send-Request $sched $bigLog ('r-' + $id) (New-Context $id) ([DqixThumbnailPriority]::Selected) }
    $fill=0
    while($sched.QueuedCount -lt [DqixThumbnailScheduler]::MaxQueued -and $fill -lt 600){
        $fillId=('fill-{0:d4}' -f $fill);$fill++
        Send-Request $sched $bigLog ('r-' + $fillId) (New-Context $fillId) ([DqixThumbnailPriority]::Background)
    }
    Assert 'Queue reaches its 512 bound while one worker is blocked' ($sched.QueuedCount -eq [DqixThumbnailScheduler]::MaxQueued -and [SchedProbeGenerator]::Active -eq 1 -and [SchedProbeGenerator]::StartedCount -eq 1)
    $droppedOrder=@()
    foreach($n in @('x1','x2','x3','x4')){
        Send-Request $sched $bigLog ('r-' + $n) (New-Context $n) ([DqixThumbnailPriority]::Background)
        $expectedDrop=@('i0','i1','i2','b0')[$droppedOrder.Count]
        if(-not (Wait-Result $bigLog ('r-' + $expectedDrop))){ throw "Timed out waiting for dropped r-$expectedDrop" }
        $droppedOrder+=($bigLog.Find(('r-' + $expectedDrop)).Status -eq [DqixThumbnailStatus]::Cancelled)
    }
    Send-Request $sched $bigLog 'r-snew' (New-Context 'snew') ([DqixThumbnailPriority]::Selected)
    $snewDropped=Wait-Result $bigLog 'r-b1'
    $droppedOrder+=($bigLog.Find('r-b1') -ne $null -and $bigLog.Find('r-b1').Status -eq [DqixThumbnailStatus]::Cancelled)
    Assert 'Overflow drops the oldest Idle, then oldest Background requests, and never a Selected request' ($droppedOrder.Count -eq 5 -and ($droppedOrder -notcontains $false) -and $snewDropped -and $sched.QueuedCount -eq [DqixThumbnailScheduler]::MaxQueued)
    $totalSent=1 + $firstIds.Count + $bgIds.Count + $pfIds.Count + $visIds.Count + $selIds.Count + $fill + 5
    [SchedProbeGenerator]::Open()
    [SchedProbeGenerator]::IgnoreCancellation=$false
    $drained=Wait-Idle $sched
    [void](Wait-Count $bigLog $totalSent 8000)
    $start=[SchedProbeGenerator]::StartSnapshot()
    $selectedOrder=@('blocker','s0','s1','s2','snew','v0','v1','v2','p0','p1','p2','b2')
    $orderOk=$start.Length -eq ($totalSent - 5)
    if($orderOk){ for($i=0;$i -lt $selectedOrder.Count;$i++){ if($start[$i] -ne $selectedOrder[$i]){ $orderOk=$false } } }
    $delivered=$bigLog.Count
    $allSelectedRan=$true
    foreach($rid in @('r-s0','r-s1','r-s2','r-snew')){ $rr=$bigLog.Find($rid); if($rr -eq $null -or $rr.Status -ne [DqixThumbnailStatus]::Unavailable){ $allSelectedRan=$false } }
    Assert 'Selected and in-flight work survives queue pressure and runs first after the blocker' ($drained -and $orderOk -and $allSelectedRan -and $delivered -eq $totalSent)
    Close-Sched $o

    # --- Graceful shutdown: bounded wait, queued work dropped, new requests refused ---
    [SchedProbeGenerator]::Reset()
    $o=New-Sched 'shutdown' 2
    $sched=$o.Scheduler;$cache=$o.Cache
    [SchedProbeGenerator]::BlockAll=$true
    $log=New-Log
    Send-Request $sched $log 'r-shut-a' (New-Context 'shut-a') ([DqixThumbnailPriority]::Selected)
    Send-Request $sched $log 'r-shut-b' (New-Context 'shut-b') ([DqixThumbnailPriority]::Selected)
    $clock=[Diagnostics.Stopwatch]::StartNew()
    while([SchedProbeGenerator]::StartedCount -lt 2 -and $clock.ElapsedMilliseconds -lt 4000){ Start-Sleep -Milliseconds 5 }
    for($qi=0;$qi -lt 10;$qi++){ Send-Request $sched $log ('r-queued-' + $qi) (New-Context ('queued-' + $qi)) ([DqixThumbnailPriority]::Background) }
    $sched.BeginShutdown()
    $stopped=$sched.WaitForShutdown(5000)
    Start-Sleep -Milliseconds 40
    $droppedQueued=$true
    for($qi=0;$qi -lt 10;$qi++){ if($log.Find(('r-queued-' + $qi)) -ne $null){ $droppedQueued=$false } }
    $inflightOk=$true
    foreach($rid in @('r-shut-a','r-shut-b')){ $rr=$log.Find($rid); if($rr -ne $null -and $rr.Status -ne [DqixThumbnailStatus]::Cancelled){ $inflightOk=$false } }
    Assert 'Shutdown cancels in-flight tokens, drops queued jobs and completes within the bounded wait' ($stopped -and $sched.QueuedCount -eq 0 -and $sched.ActiveWorkers -eq 0 -and [SchedProbeGenerator]::CancelledCount -ge 2 -and $droppedQueued -and $inflightOk)
    $afterLog=New-Log
    Send-Request $sched $afterLog 'r-after' (New-Context 'after') ([DqixThumbnailPriority]::Selected)
    $afterWait=Wait-Result $afterLog 'r-after'
    Assert 'A request submitted after shutdown completes at once as Cancelled' ($afterWait -and $afterLog.Find('r-after').Status -eq [DqixThumbnailStatus]::Cancelled)
    Close-Sched $o

    [SchedProbeGenerator]::Reset()
    $o=New-Sched 'shutdown-wait' 1
    $sched=$o.Scheduler
    [SchedProbeGenerator]::BlockAll=$true
    [SchedProbeGenerator]::IgnoreCancellation=$true
    $log=New-Log
    Send-Request $sched $log 'r-stuck' (New-Context 'stuck') ([DqixThumbnailPriority]::Selected)
    $clock=[Diagnostics.Stopwatch]::StartNew()
    while([SchedProbeGenerator]::StartedCount -lt 1 -and $clock.ElapsedMilliseconds -lt 4000){ Start-Sleep -Milliseconds 5 }
    $sched.BeginShutdown()
    $early=$sched.WaitForShutdown(120)
    [SchedProbeGenerator]::Open()
    $late=$sched.WaitForShutdown(5000)
    Assert 'WaitForShutdown returns false for a generator that ignores cancellation, then true when it exits' ((-not $early) -and $late -and $sched.ActiveWorkers -eq 0)
    Close-Sched $o

    # --- Shared host lease per prepared workspace ---
    [SchedProbeGenerator]::Reset()
    $before=[DqixThumbnailSchedulerHost]::ActiveSchedulerCount
    $hostWs1=Join-Path $run 'host-one';$hostWs2=Join-Path $run 'host-two'
    [IO.Directory]::CreateDirectory($hostWs1)|Out-Null;[IO.Directory]::CreateDirectory($hostWs2)|Out-Null
    $leaseA=[DqixThumbnailSchedulerHost]::Acquire($hostWs1,$gen,2)
    $leaseB=[DqixThumbnailSchedulerHost]::Acquire($hostWs1,$gen,6)
    $leaseOther=[DqixThumbnailSchedulerHost]::Acquire($hostWs2,$gen,3)
    Assert 'The host shares one scheduler and cache per workspace and keeps other workspaces separate' ([object]::ReferenceEquals($leaseA.Scheduler,$leaseB.Scheduler) -and [object]::ReferenceEquals($leaseA.Cache,$leaseB.Cache) -and -not [object]::ReferenceEquals($leaseA.Scheduler,$leaseOther.Scheduler) -and $leaseA.Scheduler.MaxWorkers -eq 2 -and $leaseOther.Scheduler.MaxWorkers -eq 3 -and [DqixThumbnailSchedulerHost]::ActiveSchedulerCount -eq ($before + 2))
    $leaseA.Release()
    Assert 'Releasing one lease keeps the shared scheduler alive for the other viewer' ([DqixThumbnailSchedulerHost]::ActiveSchedulerCount -eq ($before + 2))
    $leaseB.Release()
    $leaseOther.Release()
    Assert 'Releasing the last lease for a workspace shuts its shared scheduler and cache down' ([DqixThumbnailSchedulerHost]::ActiveSchedulerCount -eq $before)

    [pscustomobject]@{Status='passed';Checks=$checks.Count;Tests=$checks;Qualification='Phase 4 shared thumbnail scheduler contract: priorities, FIFO, identity dedupe, multi-subscriber sharing, reprioritize, cache-first, CacheOnly, failure sentinels, cancellation, ClearQueued, bounded queue drop order, shutdown, worker configuration and host lease. Fake generator only; no ROM conversion runs.'}|
        ConvertTo-Json -Depth 6|Set-Content -LiteralPath (Join-Path $run 'completion.json') -Encoding UTF8
    Write-Output "PASS: $($checks.Count) checks. Receipt: $(Join-Path $run 'completion.json')"
}finally{
    foreach($o in @($open)){
        try{$o.Scheduler.Dispose()}catch{}
        try{[void]$o.Scheduler.WaitForShutdown(2000)}catch{}
        try{$o.Cache.Dispose()}catch{}
    }
    foreach($l in $logs){
        foreach($r in @($l.Results)){ if($r.Image -ne $null){ try{$r.Image.Dispose()}catch{} } }
    }
    Clear-DqixTestRun -Path $run -Quiet
}
