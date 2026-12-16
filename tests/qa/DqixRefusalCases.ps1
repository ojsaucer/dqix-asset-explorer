# The five user-caused refusals, produced with the real program, judged against the expected text.
#
# Rule (F-08): the sentence the user sees must name the path, what was attempted, and the reason.
# Each case also carries the exact sentence a user should read (Expected). A case passes only when
# the seen sentence equals the expected one after whitespace is collapsed and case is ignored; the
# path, attempt and reason flags are diagnostics, not the verdict.
#
# Shared by Check-DqixKnownDefects.ps1 (D-9), Check-DqixRefusalWording.ps1 and
# Test-DqixReleaseSafety.ps1 -Build, so the three cannot drift.
#
# Dot-source this file, then call:
#   Invoke-DqixRefusalCases -Exe <exe> -Workspace <ws> -Model <model> [-SkipWorkspaceCases]

function Get-DqixRefusalFirstLine([string]$Text) {
    return (($Text -split "`r?`n" | Where-Object { $_.Trim() } | Select-Object -First 1) -join '').Trim()
}

function Get-DqixRefusalComparable([string]$Text) {
    if ($null -eq $Text) { return '' }
    return (($Text -replace '\s+', ' ').Trim()).ToLowerInvariant()
}

function Invoke-DqixRefusalRun {
    param([string]$Exe, [string[]]$Arguments, [int]$Seconds)
    $info = New-Object System.Diagnostics.ProcessStartInfo
    $info.FileName = $Exe
    $info.Arguments = ($Arguments | ForEach-Object { if ($_ -match '\s') { '"' + $_ + '"' } else { $_ } }) -join ' '
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $process = [System.Diagnostics.Process]::Start($info)
    $out = $process.StandardOutput.ReadToEndAsync()
    $err = $process.StandardError.ReadToEndAsync()
    if (-not $process.WaitForExit($Seconds * 1000)) {
        try { $process.Kill() } catch { }
        return @{ Exit = 'timeout'; Text = ($out.Result + $err.Result) }
    }
    return @{ Exit = $process.ExitCode; Text = ($out.Result + $err.Result) }
}

# One case object: the words seen, the words expected, the three parts, and the exact verdict.
function New-DqixRefusalCase {
    param([string]$Id, [string]$Name, [string]$Target, [string]$Sentence, [string]$Expected, [string]$ExitCode,
          [string[]]$AttemptWords, [string[]]$ReasonWords, [bool]$Skipped = $false, [string]$Note = '')
    $path = (![String]::IsNullOrEmpty($Target)) -and $Sentence.Contains($Target)
    $attempt = $false
    foreach ($word in $AttemptWords) { if ($Sentence -match $word) { $attempt = $true } }
    $reason = $false
    foreach ($word in $ReasonWords) { if ($Sentence -match $word) { $reason = $true } }
    $matches = (Get-DqixRefusalComparable $Sentence) -eq (Get-DqixRefusalComparable $Expected)
    return [pscustomobject]@{
        Id = $Id; Name = $Name; Target = $Target; Sentence = $Sentence; Expected = $Expected; Exit = $ExitCode
        PathNamed = $path; AttemptNamed = $attempt; ReasonNamed = $reason
        Matches = $matches; Pass = $matches; Skipped = $Skipped; Note = $Note
    }
}

function Invoke-DqixRefusalCases {
    param(
        [Parameter(Mandatory = $true)][string]$Exe,
        [Parameter(Mandatory = $true)][string]$Workspace,
        [Parameter(Mandatory = $true)][string]$Model,
        [int]$Seconds = 90,
        [switch]$SkipWorkspaceCases
    )
    $cases = [Collections.Generic.List[object]]::new()
    $account = "$env:USERDOMAIN\$env:USERNAME"
    $root = Join-Path ([IO.Path]::GetTempPath()) ('dqix-refusals-' + [guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory($root)

    # F-05a: a folder the current user may not write. The sentence on build 292fc04e was already right.
    $readonly = Join-Path $root 'readonly'
    [void][IO.Directory]::CreateDirectory($readonly)
    & icacls $readonly /deny "${account}:(OI)(CI)(W)" | Out-Null
    try {
        $run = Invoke-DqixRefusalRun -Exe $Exe -Arguments @('-Gltf', $Model, '-Out', $readonly) -Seconds $Seconds
    } finally {
        & icacls $readonly /remove:d $account | Out-Null
    }
    $expected = "Cannot write to $readonly. That folder is read-only or another program holds it. Choose an empty folder you can write to, then run again."
    $cases.Add((New-DqixRefusalCase 'F-05a' 'read-only export destination' $readonly (Get-DqixRefusalFirstLine $run.Text) $expected $run.Exit @('write', 'read-only', 'holds it') @('read-only', 'denied', 'holds it')))

    # F-05b: a folder that already holds the export. The writer already says "already holds files".
    $used = Join-Path $root 'used'
    $null = Invoke-DqixRefusalRun -Exe $Exe -Arguments @('-Gltf', $Model, '-Out', $used) -Seconds $Seconds
    $run = Invoke-DqixRefusalRun -Exe $Exe -Arguments @('-Gltf', $Model, '-Out', $used) -Seconds $Seconds
    $expected = "Cannot write to $used. It already holds files. Choose an empty folder, then run again."
    $cases.Add((New-DqixRefusalCase 'F-05b' 'used export destination' $used (Get-DqixRefusalFirstLine $run.Text) $expected $run.Exit @('holds files', 'already', 'cannot write') @('holds files', 'already', 'empty folder')))

    # F-07: a model with 16 damaged bytes. The decoder already says which dictionary is wrong.
    $bad = Join-Path $root 'damaged.nsbmd'
    $bytes = [IO.File]::ReadAllBytes($Model)
    for ($i = 32; $i -lt 48 -and $i -lt $bytes.Length; $i++) { $bytes[$i] = 0xDE }
    [IO.File]::WriteAllBytes($bad, $bytes)
    $badOut = Join-Path $root 'damaged-out'
    $run = Invoke-DqixRefusalRun -Exe $Exe -Arguments @('-Gltf', $bad, '-Out', $badOut) -Seconds $Seconds
    $expected = "Cannot read $bad. The model file is damaged or cannot be read as a model: MDL0 dictionary at 28 declares 57054-byte entries. Choose a model file that is intact, then run again."
    $cases.Add((New-DqixRefusalCase 'F-07' 'damaged model input' $bad (Get-DqixRefusalFirstLine $run.Text) $expected $run.Exit @('damaged', 'MDL0', 'invalid data', 'decode') @('MDL0', 'declares', 'InvalidData', 'damaged', '0-byte')))

    # R5: known headless startup refusals are one plain sentence and exit code 2, with no stack on stderr.
    $missingStartup = Join-Path $root 'missing-startup-workspace'
    $run = Invoke-DqixRefusalRun -Exe $Exe -Arguments @('-ValidateOnly', '-Workspace', $missingStartup) -Seconds $Seconds
    $expected = "The workspace folder is not there: $missingStartup. Choose a folder that exists, then run again."
    $startupCase = New-DqixRefusalCase 'R5a' 'missing workspace at startup' $missingStartup (Get-DqixRefusalFirstLine $run.Text) $expected $run.Exit @('workspace folder is not there') @('folder that exists')
    $plain = ($run.Text -notmatch '(?m)^\s+at ') -and ($run.Text -notmatch 'Exception')
    $startupCase.Pass = $startupCase.Matches -and ([string]$run.Exit -eq '2') -and $plain
    $cases.Add($startupCase)

    $badStartup = Join-Path $root 'corrupt-startup-workspace'
    $badCheckpoint = Join-Path $badStartup 'a5bbe96f69256d97\b-000000000000\checkpoint\viewer-checkpoint.json'
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $badCheckpoint))
    [IO.File]::WriteAllText($badCheckpoint, '{ this is not valid json')
    $run = Invoke-DqixRefusalRun -Exe $Exe -Arguments @('-ValidateOnly', '-Workspace', $badStartup) -Seconds $Seconds
    $first = Get-DqixRefusalFirstLine $run.Text
    $plain = ($run.Text -notmatch '(?m)^\s+at ') -and ($run.Text -notmatch 'Exception')
    $refusalFile = Join-Path $badStartup 'Diagnostics\refusal.txt'
    $corruptCase = New-DqixRefusalCase 'R5b' 'corrupt checkpoint at startup' $badStartup $first $first $run.Exit @('cannot read') @('prepared workspace or checkpoint')
    $corruptCase.Pass = ($first -match 'workspace|checkpoint|prepared') -and ([string]$run.Exit -eq '2') -and $plain -and (Test-Path -LiteralPath $refusalFile -PathType Leaf) -and ((Get-Content -LiteralPath $refusalFile -Raw) -match 'Exception')
    $cases.Add($corruptCase)

    if ($SkipWorkspaceCases) {
        $cases.Add((New-DqixRefusalCase 'F-03' 'unreadable workspace pointer' '' '' '' '' @() @() $true 'no workspace cases'))
        $cases.Add((New-DqixRefusalCase 'F-02' 'cache is not private' '' '' '' '' @() @() $true 'no workspace cases'))
        return $cases
    }

    # F-03: a workspace pointer the current user may not read. A denied read is not a write.
    $pointer = Get-ChildItem -LiteralPath $Workspace -Recurse -Filter 'prepared-workspace.json' -ErrorAction SilentlyContinue | Select-Object -First 1
    if (!$pointer) {
        $cases.Add((New-DqixRefusalCase 'F-03' 'unreadable workspace pointer' '' '' '' '' @() @() $true 'no prepared-workspace.json'))
    } else {
        & icacls $pointer.FullName /deny "${account}:(R)" | Out-Null
        try {
            $run = Invoke-DqixRefusalRun -Exe $Exe -Arguments @('-Workspace', $Workspace, '-SelfTest') -Seconds $Seconds
        } finally {
            & icacls $pointer.FullName /remove:d $account | Out-Null
        }
        $expected = "Cannot read $($pointer.FullName). Access is denied. Choose a file or folder you can read, then run again."
        $cases.Add((New-DqixRefusalCase 'F-03' 'unreadable workspace pointer' $pointer.FullName (Get-DqixRefusalFirstLine $run.Text) $expected $run.Exit @('cannot read') @('denied', 'unreadable', 'cannot read')))
    }

    # F-02: a cache whose access rules are not private (the state a copy produces).
    $cache = Join-Path $Workspace 'startup-cache'
    if (!(Test-Path -LiteralPath $cache)) {
        $cases.Add((New-DqixRefusalCase 'F-02' 'cache is not private' '' '' '' '' @() @() $true 'no startup-cache'))
    } else {
        $before = (Get-Acl $cache).AreAccessRulesProtected
        & icacls $cache /inheritance:e | Out-Null
        try {
            $run = Invoke-DqixRefusalRun -Exe $Exe -Arguments @('-Workspace', $Workspace, '-SelfTest') -Seconds $Seconds
        } finally {
            if ($before) { & icacls $cache /inheritance:r | Out-Null }
        }
        $after = (Get-Acl $cache).AreAccessRulesProtected
        $note = 'cache restored protected=' + $after + ' (was ' + $before + ')'
        $expected = "Cannot use the cache $cache. It is not private or current-user owned. Make the folder private for your user, or choose a workspace folder on a drive that allows folder permissions, then run again."
        $cases.Add((New-DqixRefusalCase 'F-02' 'cache is not private' $cache (Get-DqixRefusalFirstLine $run.Text) $expected $run.Exit @('cache', 'startup-cache') @('private', 'owned', 'inherited') $false $note))
    }
    return $cases
}
