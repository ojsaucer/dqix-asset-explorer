<# Synthetic durable-save fault tests. No UI, ROM, user projects or preparation. #>
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
. "$PSScriptRoot\DqixPortableProject.ps1"
$tmp=Join-Path $env:LOCALAPPDATA ('Temp\opencode\sj-'+[guid]::NewGuid().ToString('N').Substring(0,12))
[void][IO.Directory]::CreateDirectory($tmp)
$script:checks=0; $script:cases=0
function Assert([bool]$Ok,[string]$Name) { if(!$Ok){throw "FAIL: $Name"}; $script:checks++ }
function Reject([scriptblock]$Action,[string]$Name) { $bad=$false; try{& $Action | Out-Null}catch{$bad=$true}; Assert $bad $Name }
$validate=[Action[string]]{param($json) $obj=[DqixDurableJson]::Parse($json); [void][DqixDurableJson]::Version($obj,'fixture'); if(!$obj.ContainsKey('value')){throw 'missing value'} }
$old='{"schemaVersion":1,"value":"old"}'; $new='{"schemaVersion":1,"value":"new"}'
function FileCase {
    $script:cases++; $path=Join-Path $tmp ('save'+$script:cases+'.json')
    [IO.File]::WriteAllText($path,$old); return $path
}
function Known([string]$Path) {
    $valid=$false
    if(Test-Path -LiteralPath $Path) { $bytes=[IO.File]::ReadAllText($Path); $valid=($bytes -ceq $old -or $bytes -ceq $new) }
    if(!$valid) {
        $info=[DqixDurableJson]::Inspect($Path)
        $valid=($info -and $info.State -eq 'OriginalRetained' -and [IO.File]::ReadAllText($info.Previous) -ceq $old)
    }
    Assert $valid 'failure retains known valid original/new, never partial authoritative data'
}
$path=FileCase
$sameFault=[Action[string]]{param($stage) if($stage -eq 'after-stage'){throw 'interrupted unchanged save'} }
Reject { [DqixDurableJson]::Write($path,$old,$validate,$sameFault,$false) } 'unchanged JSON save can be interrupted safely'
Assert (([DqixDurableJson]::Inspect($path)).State -eq 'OriginalIntact') 'equal old/new hashes are not falsely ambiguous'
[DqixDurableJson]::Recover($path,$validate) | Out-Null
Assert ([IO.File]::ReadAllText($path) -ceq $old) 'unchanged-save recovery preserves exact bytes'
foreach($rename in @($false,$true)) {
    $points=@('before-journal','after-journal','before-stage','after-stage','before-complete','after-complete')
    if($rename){$points+=@('before-old-move','after-old-move','before-new-move','after-new-move')}
    else{$points+=@('before-replace','after-replace')}
    foreach($point in $points) {
        $path=FileCase; $script:point=$point
        $fault=[Action[string]]{param($stage) if($stage -eq $script:point){ if($stage -eq 'before-stage'){throw [UnauthorizedAccessException]::new('injected access denied')}; throw [IO.IOException]::new('injected interrupted/disk-full boundary '+$stage) } }
        Reject { [DqixDurableJson]::Write($path,$new,$validate,$fault,$rename) } "save transition $point rename=$rename raises"
        Known $path
        $info=[DqixDurableJson]::Inspect($path)
        if($info) {
            Assert ($info.State -ne 'Ambiguous') 'transition state is hash-determined'
            Reject { [DqixDurableJson]::Write($path,$new,$validate) } 'pending transaction blocks another save'
            [DqixDurableJson]::Recover($path,$validate) | Out-Null
            Assert ($null -eq [DqixDurableJson]::Inspect($path)) 'explicit recovery resolves journal'
        }
        Assert (([IO.File]::ReadAllText($path)) -in @($old,$new)) 'recovery selects only exact original or committed new'
        foreach($previous in @(Get-ChildItem -LiteralPath $tmp -Filter ((Split-Path $path -Leaf)+'.previous-*'))) {
            Assert ([IO.File]::ReadAllText($previous.FullName) -ceq $old) 'retained last-save backup bytes are exact'
        }
    }
}
# Actual Windows access/sharing denial during replace, not merely a thrown label.
$path=FileCase
$held=[IO.File]::Open($path,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
try { Reject { [DqixDurableJson]::Write($path,$new,$validate) } 'actual replacement access/sharing failure is retained, not silently fallen back' }
finally { $held.Dispose() }
Assert ([IO.File]::ReadAllText($path) -ceq $old) 'actual access denial preserves original bytes'
[DqixDurableJson]::Recover($path,$validate) | Out-Null

# A partial write is retained as evidence; recovery must not mistake it for the
# last valid save or overwrite it with reconstructed bytes.
$path=FileCase; $script:partialPath=$path
$partial=[Action[string]]{param($stage) if($stage -eq 'before-stage') { $i=[DqixDurableJson]::Inspect($script:partialPath); [IO.File]::WriteAllText($i.Temporary,'{"schemaVersion":'); throw [IO.IOException]::new('simulated disk-full partial stage') } }
Reject { [DqixDurableJson]::Write($path,$new,$validate,$partial,$false) } 'partial staged write failure raised'
$partialInfo=[DqixDurableJson]::Inspect($path)
Assert ($partialInfo.State -eq 'OriginalIntact') 'partial staged JSON never becomes authoritative'
[DqixDurableJson]::Recover($path,$validate) | Out-Null
Assert ([IO.File]::ReadAllText($partialInfo.Temporary) -ceq '{"schemaVersion":') 'recovery retains partial stage evidence byte-for-byte'
Assert ([IO.File]::ReadAllText($path) -ceq $old) 'partial-write recovery preserves last valid save'

foreach($point in @('after-journal','after-stage','before-new-move','after-new-move','after-complete')) {
    $script:cases++; $path=Join-Path $tmp ('create'+$script:cases+'.json'); $script:point=$point
    $fault=[Action[string]]{param($stage) if($stage -eq $script:point){throw 'interrupted initial create'} }
    Reject { [DqixDurableJson]::Write($path,$new,$validate,$fault,$false) } 'initial-create fault raised'
    $initial=[DqixDurableJson]::Inspect($path)
    if($initial) { Assert ($initial.State -in @('UncommittedCreate','CommittedNew')) 'initial create has no invented previous save'; [DqixDurableJson]::Recover($path,$validate) | Out-Null }
    Assert (!(Test-Path -LiteralPath $path) -or [IO.File]::ReadAllText($path) -ceq $new) 'initial-create recovery leaves absent or complete valid new JSON'
}

$path=FileCase
$stopAfterReplace=[Action[string]]{param($stage) if($stage -eq 'after-replace'){throw 'committed but incomplete journal'} }
Reject { [DqixDurableJson]::Write($path,$new,$validate,$stopAfterReplace,$false) } 'create committed-new recovery record'
$committed=[DqixDurableJson]::Inspect($path)
[IO.File]::WriteAllText($committed.Previous,'damaged previous copy')
Assert (([DqixDurableJson]::Inspect($path)).State -eq 'Ambiguous') 'damaged previous save invalidates recovery confidence'
Reject { [DqixDurableJson]::Recover($path,$validate) } 'damaged previous evidence is not silently certified'
Assert ([IO.File]::ReadAllText($path) -ceq $new) 'damaged previous copy does not destroy valid committed new save'

# Staged bytes are rehashed before replacement.
$path=FileCase; $script:tamperPath=$path
$tamper=[Action[string]]{param($stage) if($stage -eq 'after-stage') { $stageFile=Get-ChildItem -LiteralPath (Split-Path $script:tamperPath) -Filter ((Split-Path $script:tamperPath -Leaf)+'.pending-*') | Select-Object -First 1; [IO.File]::WriteAllText($stageFile.FullName,'damaged stage') } }
Reject { [DqixDurableJson]::Write($path,$new,$validate,$tamper,$false) } 'tampered stage rejected before target replacement'
Assert ([IO.File]::ReadAllText($path) -ceq $old) 'stage tamper cannot replace original'
[DqixDurableJson]::Recover($path,$validate) | Out-Null

foreach($point in @('before-recovery-copy','after-recovery-copy','before-recovery-install','after-recovery-install','before-recovery-complete','after-recovery-complete')) {
    $path=FileCase
    $stop=[Action[string]]{param($stage) if($stage -eq 'after-old-move'){throw 'interrupted rename'} }
    Reject { [DqixDurableJson]::Write($path,$new,$validate,$stop,$true) } 'create recoverable rename gap'
    $script:point=$point
    $fault=[Action[string]]{param($stage) if($stage -eq $script:point){throw [IO.IOException]::new('recovery interruption '+$stage)} }
    Reject { [DqixDurableJson]::Recover($path,$validate,$fault) } "recovery transition $point raises"
    Known $path
    [DqixDurableJson]::Recover($path,$validate) | Out-Null
    Assert ([IO.File]::ReadAllText($path) -ceq $old) 'retry recovery preserves original and never overwrites unknown data'
}

$path=FileCase
$stop=[Action[string]]{param($stage) if($stage -eq 'after-stage'){throw 'stop after stage'} }
Reject { [DqixDurableJson]::Write($path,$new,$validate,$stop,$false) } 'create journal for negative recovery probes'
$journal=$path+'.dqix-journal.json'; $journalBytes=[IO.File]::ReadAllText($journal)
foreach($bad in @('{bad',($journalBytes.Replace('"schemaVersion":1','"schemaVersion":999')),($journalBytes.Replace('"targetName":','"wrongTargetName":')))) {
    [IO.File]::WriteAllText($journal,$bad)
    $count=@(Get-ChildItem -LiteralPath $tmp -Force).Count
    Reject { [DqixDurableJson]::Recover($path,$validate) } 'corrupt/future/misdirected journal cannot recover or overwrite'
    Assert ([IO.File]::ReadAllText($journal) -ceq $bad -and [IO.File]::ReadAllText($path) -ceq $old) 'corrupt evidence and target unchanged'
    Assert (@(Get-ChildItem -LiteralPath $tmp -Force).Count -eq $count) 'invalid journal recovery makes no new files'
}
[IO.File]::WriteAllText($journal,$journalBytes)
[IO.File]::WriteAllText($path,'{"schemaVersion":1,"value":"unknown external write"}')
Assert (([DqixDurableJson]::Inspect($path)).State -eq 'Ambiguous') 'unrecognized target hash is ambiguous'
Reject { [DqixDurableJson]::Recover($path,$validate) } 'ambiguous recovery refuses overwrite'
Assert ([IO.File]::ReadAllText($path).Contains('unknown external write')) 'unknown external data remains untouched'

# Unknown newer existing and candidate versions fail before any gate/journal write.
$path=FileCase; [IO.File]::WriteAllText($path,'{"schemaVersion":999,"value":"future"}')
$count=@(Get-ChildItem -LiteralPath $tmp -Force).Count
Reject { [DqixDurableJson]::Write($path,$new,$validate) } 'future existing JSON fails before writes'
Assert (@(Get-ChildItem -LiteralPath $tmp -Force).Count -eq $count) 'future existing JSON creates no gate/journal'
$path=FileCase; $count=@(Get-ChildItem -LiteralPath $tmp -Force).Count
Reject { [DqixDurableJson]::Write($path,'{"schemaVersion":2,"value":"future"}',$validate) } 'future candidate JSON fails before writes'
Assert (@(Get-ChildItem -LiteralPath $tmp -Force).Count -eq $count) 'future candidate creates no gate/journal'

# Abruptly exit ONLY a child created by this test at a real journaled rename gap.
$path=FileCase; $childScript=Join-Path $tmp 'interrupt.ps1'
$loader=(Join-Path $PSScriptRoot 'DqixPortableProject.ps1').Replace("'","''")
$quotedPath=$path.Replace("'","''")
@"
`$ErrorActionPreference='Stop'
. '$loader'
`$validate=[Action[string]]{param(`$json) [void][DqixDurableJson]::Parse(`$json)}
`$fault=[Action[string]]{param(`$stage) if(`$stage -eq 'after-old-move'){[Environment]::Exit(73)}}
[DqixDurableJson]::Write('$quotedPath','$new',`$validate,`$fault,`$true)
exit 99
"@ | Set-Content -LiteralPath $childScript -Encoding UTF8
$start=[Diagnostics.ProcessStartInfo]::new(); $start.FileName=Join-Path $PSHOME 'powershell.exe'
$start.Arguments='-NoProfile -ExecutionPolicy Bypass -File "'+$childScript+'"'; $start.UseShellExecute=$false; $start.CreateNoWindow=$true
$start.RedirectStandardOutput=$true; $start.RedirectStandardError=$true
$child=[Diagnostics.Process]::new(); $child.StartInfo=$start; $started=$false
try {
    $started=$child.Start(); if(!$started){throw 'child did not start'}
    $stdout=$child.StandardOutput.ReadToEndAsync(); $stderr=$child.StandardError.ReadToEndAsync()
    if(!$child.WaitForExit(30000)){throw 'owned interruption child timed out'}
    if(![Threading.Tasks.Task]::WaitAll([Threading.Tasks.Task[]]@($stdout,$stderr),5000)){throw 'child streams timed out'}
    [IO.File]::WriteAllText((Join-Path $tmp 'interrupt.stdout'),$stdout.Result); [IO.File]::WriteAllText((Join-Path $tmp 'interrupt.stderr'),$stderr.Result)
    Assert ($child.ExitCode -eq 73) 'owned process actually exited at interruption boundary'
} finally { if($started -and !$child.HasExited){$child.Kill(); [void]$child.WaitForExit(5000)}; $child.Dispose() }
Assert (([DqixDurableJson]::Inspect($path)).State -eq 'OriginalRetained') 'process interruption is detected from journal and hashes'
[DqixDurableJson]::Recover($path,$validate) | Out-Null
Assert ([IO.File]::ReadAllText($path) -ceq $old) 'abrupt process interruption recovers original last save'
Write-Output "PASS: $script:checks durable JSON checks. Synthetic evidence: $tmp"
