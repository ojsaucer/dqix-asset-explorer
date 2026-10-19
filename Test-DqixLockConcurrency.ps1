<# Real simultaneous acquisition via kernel-event barrier; no sleep ordering. #>
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
. "$PSScriptRoot\DqixPortableProject.ps1"
$tmp=Join-Path $env:LOCALAPPDATA ('Temp\opencode\sl-'+[guid]::NewGuid().ToString('N').Substring(0,12))
New-DqixPortableRoot $tmp | Out-Null
$id=New-DqixProject $tmp 'Simultaneous lock fixture'; $project=Join-Path $tmp ('projects\'+$id)
$script:checks=0
function Assert([bool]$Ok,[string]$Name) { if(!$Ok){throw "FAIL: $Name"}; $script:checks++ }
function Reject([scriptblock]$Action,[string]$Name) { $bad=$false;try{& $Action|Out-Null}catch{$bad=$true};Assert $bad $Name }
$prefix='Local\DqixLock-'+[guid]::NewGuid().ToString('N')
$events=@{}
foreach($name in @('go','release','ready1','ready2','attempt1','attempt2')) { $events[$name]=[Threading.EventWaitHandle]::new($false,[Threading.EventResetMode]::ManualReset,$prefix+'-'+$name) }
$loader=(Join-Path $PSScriptRoot 'DqixPortableProject.ps1').Replace("'","''")
$projectQuoted=$project.Replace("'","''"); $tmpQuoted=$tmp.Replace("'","''")
$worker=Join-Path $tmp 'worker.ps1'
@"
param([int]`$Worker)
`$ErrorActionPreference='Stop'
. '$loader'
`$ready=[Threading.EventWaitHandle]::OpenExisting('$prefix-ready'+`$Worker)
`$go=[Threading.EventWaitHandle]::OpenExisting('$prefix-go')
`$release=[Threading.EventWaitHandle]::OpenExisting('$prefix-release')
`$attempt=[Threading.EventWaitHandle]::OpenExisting('$prefix-attempt'+`$Worker)
`$won=`$false
try {
    [void]`$ready.Set()
    if(!`$go.WaitOne(30000)){throw 'start barrier timed out'}
    try { New-DqixProjectLock '$projectQuoted' | Out-Null; `$won=`$true } catch { }
    `$result=[ordered]@{worker=`$Worker;won=`$won;pid=`$PID;start=[Diagnostics.Process]::GetCurrentProcess().StartTime.ToUniversalTime().ToString('o');nonownerReleaseRejected=`$false}
    if(!`$won) {
        try { Remove-DqixProjectLock '$projectQuoted' } catch { `$result.nonownerReleaseRejected=`$true }
    }
    `$result | ConvertTo-Json | Set-Content -LiteralPath ('$tmpQuoted\result'+`$Worker+'.json') -Encoding UTF8
    [void]`$attempt.Set()
    if(`$won) {
        if(!`$release.WaitOne(30000)){throw 'release barrier timed out'}
        Remove-DqixProjectLock '$projectQuoted'
    }
} finally { `$ready.Dispose(); `$go.Dispose(); `$release.Dispose(); `$attempt.Dispose() }
"@ | Set-Content -LiteralPath $worker -Encoding UTF8
$children=[Collections.Generic.List[object]]::new()
function StartChild([string]$Script,[string]$Arguments) {
    $s=[Diagnostics.ProcessStartInfo]::new(); $s.FileName=Join-Path $PSHOME 'powershell.exe'
    $s.Arguments='-NoProfile -ExecutionPolicy Bypass -File "'+$Script+'" '+$Arguments
    $s.UseShellExecute=$false; $s.CreateNoWindow=$true; $s.RedirectStandardOutput=$true; $s.RedirectStandardError=$true
    $p=[Diagnostics.Process]::new(); $p.StartInfo=$s
    if(!$p.Start()){throw 'owned lock child failed to start'}
    $entry=@{Process=$p;Stdout=$p.StandardOutput.ReadToEndAsync();Stderr=$p.StandardError.ReadToEndAsync()}
    $children.Add($entry); return $entry
}
function FinishChild($Entry,[int]$Expected) {
    $p=$Entry.Process
    if(!$p.WaitForExit(30000)){throw 'owned lock child timed out'}
    if(![Threading.Tasks.Task]::WaitAll([Threading.Tasks.Task[]]@($Entry.Stdout,$Entry.Stderr),5000)){throw 'child streams timed out'}
    [IO.File]::WriteAllText((Join-Path $tmp ($p.Id.ToString()+'.stdout')),$Entry.Stdout.Result)
    [IO.File]::WriteAllText((Join-Path $tmp ($p.Id.ToString()+'.stderr')),$Entry.Stderr.Result)
    Assert ($p.ExitCode -eq $Expected) 'owned worker returned expected exit code'
}
try {
    $a=StartChild $worker '-Worker 1'; $b=StartChild $worker '-Worker 2'
    Assert ($events.ready1.WaitOne(30000) -and $events.ready2.WaitOne(30000)) 'both processes reach ready barrier before either acquisition'
    [void]$events.go.Set()
    Assert ($events.attempt1.WaitOne(15000) -and $events.attempt2.WaitOne(15000)) 'both simultaneous acquisition attempts finish before owner release'
    $results=@((Get-Content -LiteralPath (Join-Path $tmp 'result1.json') -Raw | ConvertFrom-Json),(Get-Content -LiteralPath (Join-Path $tmp 'result2.json') -Raw | ConvertFrom-Json))
    Assert (@($results | Where-Object won).Count -eq 1) 'exactly one simultaneous process owns the project'
    Assert (@($results | Where-Object { !$_.won -and $_.nonownerReleaseRejected }).Count -eq 1) 'losing process cannot release winning ownership'
    $lock=Join-Path $project 'project.lock'
    Reject { [IO.File]::WriteAllText($lock,'corrupt') } 'active ownership record cannot be corrupted by another process'
    Reject { Remove-DqixProjectLock $project } 'unrelated scope cannot release the live owner'
    Reject { New-DqixProjectLock $project -RecoverStale } 'stale recovery cannot steal active kernel gate'
    [void]$events.release.Set(); FinishChild $a 0; FinishChild $b 0
    Assert (!(Test-Path -LiteralPath $lock)) 'owner close removes only its own protected record'
    $fso=New-Object -ComObject Scripting.FileSystemObject
    $shortPath=$fso.GetFolder($project).ShortPath
    Assert ([DqixDurableJson]::SafePath($shortPath) -ieq [DqixDurableJson]::SafePath($project)) '8.3/project aliases canonicalize to one gate domain'
    $aliasLease=[DqixPortableProject]::AcquireLock($project)
    try { Reject { [DqixPortableProject]::AcquireLock($shortPath) } 'project alias cannot acquire a second writer lease' }
    finally { $aliasLease.Dispose(); [void][Runtime.InteropServices.Marshal]::ReleaseComObject($fso) }
    # Dead-process, PID reuse and live-owner metadata cases use only our fixture.
    $winner=@($results|Where-Object won)[0]
    function StaleRecord([int]$ProcessId,[string]$Started,[string]$Machine=$env:COMPUTERNAME) {
        @{schemaVersion=1;kind='dqix-project-lock';projectId=$id;token=[guid]::NewGuid().ToString('N');machine=$Machine;processId=$ProcessId;processStartUtc=$Started} | ConvertTo-Json | Set-Content -LiteralPath $lock -Encoding UTF8
    }
    StaleRecord $winner.pid $winner.start
    Reject { New-DqixProjectLock $project } 'stale record needs explicit recovery consent'
    New-DqixProjectLock $project -RecoverStale | Out-Null
    Remove-DqixProjectLock $project
    Assert (@(Get-ChildItem -LiteralPath $project -Filter 'project.lock.stale-*').Count -eq 1) 'dead-owner record quarantined rather than deleted'
    $liveStart=[Diagnostics.Process]::GetCurrentProcess().StartTime.ToUniversalTime().ToString('o')
    StaleRecord $PID $liveStart
    $before=[IO.File]::ReadAllText($lock)
    Reject { New-DqixProjectLock $project -RecoverStale } 'live PID and start time cannot be reclaimed'
    Assert ([IO.File]::ReadAllText($lock) -ceq $before) 'live owner record unchanged after recovery rejection'
    Remove-Item -LiteralPath $lock # only the synthetic metadata record made above
    StaleRecord $PID ([DateTimeOffset]::UtcNow.AddYears(-10).ToString('o'))
    New-DqixProjectLock $project -RecoverStale | Out-Null
    Remove-DqixProjectLock $project
    Assert (@(Get-ChildItem -LiteralPath $project -Filter 'project.lock.stale-*').Count -eq 2) 'PID reuse distinguished by process start time'
    StaleRecord $winner.pid $winner.start 'ANOTHER-MACHINE'
    $before=[IO.File]::ReadAllText($lock)
    Reject { New-DqixProjectLock $project -RecoverStale } 'unverifiable remote-machine owner is retained'
    Assert ([IO.File]::ReadAllText($lock) -ceq $before) 'unverifiable lock record retained byte-for-byte'
    Remove-Item -LiteralPath $lock
    [IO.File]::WriteAllText($lock,'{bad')
    Reject { New-DqixProjectLock $project -RecoverStale } 'corrupt lock cannot be blindly recovered'
    Reject { Remove-DqixProjectLock $project } 'corrupt changed lock cannot be removed by nonowner'
    Assert ([IO.File]::ReadAllText($lock) -ceq '{bad') 'corrupt evidence preserved'
    Remove-Item -LiteralPath $lock
    # Abrupt exit releases only that child's own kernel handles.
    $crash=Join-Path $tmp 'crash.ps1'
    ". '$loader'`r`nNew-DqixProjectLock '$projectQuoted' | Out-Null`r`n[Environment]::Exit(74)" | Set-Content -LiteralPath $crash -Encoding UTF8
    $c=StartChild $crash ''; FinishChild $c 74
    Assert (!(Test-Path -LiteralPath $lock)) 'abrupt owner exit releases protected record'
    New-DqixProjectLock $project | Out-Null; Remove-DqixProjectLock $project
    Assert $true 'new owner acquires after abrupt exit without stale-file deletion'
    Write-Output "PASS: $script:checks simultaneous lock checks. Synthetic evidence: $tmp"
} finally {
    [void]$events.release.Set()
    foreach($entry in $children) { $p=$entry.Process; if(!$p.HasExited -and !$p.WaitForExit(5000)){$p.Kill();[void]$p.WaitForExit(5000)}; $p.Dispose() }
    foreach($event in $events.Values){$event.Dispose()}
}
