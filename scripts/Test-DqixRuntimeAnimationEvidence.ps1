<##
.SYNOPSIS
    Bounded evidence gate for the checked-in DQIX runtime animation trace.

.DESCRIPTION
    This test only claims that the trace contains the runtime calls and queue
    records emitted by the debugger. It does not claim frame-time equivalence,
    normalized-time sampling, GIF generation, or visual correctness.
##>
[CmdletBinding()]
param(
    [string]$TracePath
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (!$TracePath) {
    $TracePath = Join-Path $PSScriptRoot 'ddebugging\dqix-equipment-trace.log'
}

if (!(Test-Path -LiteralPath $TracePath -PathType Leaf)) {
    throw "Runtime animation trace was not found: $TracePath"
}

$trace = (Resolve-Path -LiteralPath $TracePath).Path
$checks = [Collections.Generic.List[object]]::new()
$queueFrames = @{
    'md0201m.nsbca' = [Collections.Generic.HashSet[string]]::new()
    'md0201m.bcfg'  = [Collections.Generic.HashSet[string]]::new()
}
$counts = @{
    'stand' = 0
    'run'   = 0
    'create' = 0
    'add' = 0
    'apply' = 0
}
$lineNumber = 0

function Add-Check([string]$Name, [bool]$Passed, [string]$Detail) {
    $checks.Add([pscustomobject]@{
        Name = $Name
        Passed = $Passed
        Detail = $Detail
    })
}

# The trace is many millions of lines; keep this bounded to one line in memory.
$reader = [IO.StreamReader]::new($trace)
try {
    while (($line = $reader.ReadLine()) -ne $null) {
        $lineNumber++

        if ($line.StartsWith('GP2_QUEUE ') -and
            $line.Contains(' archive=data/pack_lv5/chara_pd.gp2 member=md0201m.nsbca')) {
            $frame = ($line.Split(' ') | Where-Object { $_.StartsWith('frame=') } | Select-Object -First 1).Substring(6)
            [void]$queueFrames['md0201m.nsbca'].Add($frame)
            continue
        }

        if ($line.StartsWith('GP2_QUEUE ') -and
            $line.Contains(' archive=data/pack_lv5/chara_pd.gp2 member=md0201m.bcfg')) {
            $frame = ($line.Split(' ') | Where-Object { $_.StartsWith('frame=') } | Select-Object -First 1).Substring(6)
            [void]$queueFrames['md0201m.bcfg'].Add($frame)
            continue
        }

        if ($line.StartsWith('ANIMATION_SELECT_NAME ') -and $line.Contains(' name=stand flags=')) {
            $counts['stand']++
            continue
        }

        if ($line.StartsWith('ANIMATION_SELECT_NAME ') -and $line.Contains(' name=run flags=')) {
            $counts['run']++
            continue
        }

        if ($line.StartsWith('ANIMATION_CREATE ')) {
            $counts['create']++
            continue
        }
        if ($line.StartsWith('ANIMATION_ADD ')) {
            $counts['add']++
            continue
        }
        if ($line.StartsWith('ANIMATION_APPLY ')) {
            $counts['apply']++
        }
    }
}
finally {
    $reader.Dispose()
}

$nsbcaFrames = $queueFrames['md0201m.nsbca']
$bcfgFrames = $queueFrames['md0201m.bcfg']
$pairedFrames = @($nsbcaFrames | Where-Object { $bcfgFrames.Contains($_) })

Add-Check 'md0201m.nsbca runtime queue evidence' ($nsbcaFrames.Count -gt 0) "frames=$($nsbcaFrames.Count)"
Add-Check 'md0201m.bcfg runtime queue evidence' ($bcfgFrames.Count -gt 0) "frames=$($bcfgFrames.Count)"
Add-Check 'md0201m.nsbca and md0201m.bcfg share a runtime queue frame' ($pairedFrames.Count -gt 0) "pairedFrames=$($pairedFrames -join ',')"
Add-Check 'stand animation selection evidence' ($counts['stand'] -gt 0) "events=$($counts['stand'])"
Add-Check 'run animation selection evidence' ($counts['run'] -gt 0) "events=$($counts['run'])"
Add-Check 'animation create evidence' ($counts['create'] -gt 0) "events=$($counts['create'])"
Add-Check 'animation add evidence' ($counts['add'] -gt 0) "events=$($counts['add'])"
Add-Check 'animation apply evidence' ($counts['apply'] -gt 0) "events=$($counts['apply'])"

$failed = @($checks | Where-Object { !$_.Passed })
if ($failed.Count -gt 0) {
    $details = ($failed | ForEach-Object { "$($_.Name): $($_.Detail)" }) -join '; '
    throw "Runtime animation evidence gate failed: $details"
}

[pscustomobject]@{
    Status = 'passed-with-pending-sampling'
    TracePath = $trace
    LinesScanned = $lineNumber
    Assertions = $checks.Count
    Checks = $checks.ToArray()
    QueueFrames = $pairedFrames
    StandSelections = $counts['stand']
    RunSelections = $counts['run']
    AnimationCreates = $counts['create']
    AnimationAdds = $counts['add']
    AnimationApplies = $counts['apply']
    NormalizedTimeSampling = 'pending'
    GIFSampling = 'pending'
    VisualCorrectness = 'not-asserted'
}
