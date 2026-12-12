# The five user-caused refusals, produced with the real program, judged by one rule.
#
# Rule (F-08): the sentence the user sees must name the path, the attempt (read, write, open) and the
# reason (missing, denied, not private, damaged, already holds files). Shared by
# Check-DqixKnownDefects.ps1 (D-9) and Check-DqixRefusalWording.ps1, so the two cannot drift.
#
# Dot-source this file, then call:
#   Invoke-DqixRefusalCases -Exe <exe> -Workspace <ws> -Model <model> [-SkipWorkspaceCases]

function Get-DqixRefusalFirstLine([string]$Text) {
    return (($Text -split "`r?`n" | Where-Object { $_.Trim() } | Select-Object -First 1) -join '').Trim()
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

# One case object: the words, what they name, and whether all three parts are present.
function New-DqixRefusalCase {
    param([string]$Id, [string]$Name, [string]$Target, [string]$Sentence, [string]$ExitCode,
          [string[]]$AttemptWords, [string[]]$ReasonWords, [bool]$Skipped = $false, [string]$Note = '')
    $path = (![String]::IsNullOrEmpty($Target)) -and $Sentence.Contains($Target)
    $attempt = $false
    foreach ($word in $AttemptWords) { if ($Sentence -match $word) { $attempt = $true } }
    $reason = $false
    foreach ($word in $ReasonWords) { if ($Sentence -match $word) { $reason = $true } }
    $pass = $path -and $attempt -and $reason
    return [pscustomobject]@{
        Id = $Id; Name = $Name; Target = $Target; Sentence = $Sentence; Exit = $ExitCode
        PathNamed = $path; AttemptNamed = $attempt; ReasonNamed = $reason
        Pass = $pass; Skipped = $Skipped; Note = $Note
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

    # F-05a: a folder the current user may not write.
    $readonly = Join-Path $root 'readonly'
    [void][IO.Directory]::CreateDirectory($readonly)
    & icacls $readonly /deny "${account}:(OI)(CI)(W)" | Out-Null
    try {
        $run = Invoke-DqixRefusalRun -Exe $Exe -Arguments @('-Gltf', $Model, '-Out', $readonly) -Seconds $Seconds
    } finally {
        & icacls $readonly /remove:d $account | Out-Null
    }
    $cases.Add((New-DqixRefusalCase 'F-05a' 'read-only export destination' $readonly (Get-DqixRefusalFirstLine $run.Text) $run.Exit @('write', 'read-only', 'holds it') @('read-only', 'denied', 'holds it')))

    # F-05b: a folder that already holds the export.
    $used = Join-Path $root 'used'
    $null = Invoke-DqixRefusalRun -Exe $Exe -Arguments @('-Gltf', $Model, '-Out', $used) -Seconds $Seconds
    $run = Invoke-DqixRefusalRun -Exe $Exe -Arguments @('-Gltf', $Model, '-Out', $used) -Seconds $Seconds
    $cases.Add((New-DqixRefusalCase 'F-05b' 'used export destination' $used (Get-DqixRefusalFirstLine $run.Text) $run.Exit @('holds files', 'already', 'cannot write') @('holds files', 'already', 'empty folder')))

    # F-07: a model with 16 damaged bytes.
    $bad = Join-Path $root 'damaged.nsbmd'
    $bytes = [IO.File]::ReadAllBytes($Model)
    for ($i = 32; $i -lt 48 -and $i -lt $bytes.Length; $i++) { $bytes[$i] = 0xDE }
    [IO.File]::WriteAllBytes($bad, $bytes)
    $badOut = Join-Path $root 'damaged-out'
    $run = Invoke-DqixRefusalRun -Exe $Exe -Arguments @('-Gltf', $bad, '-Out', $badOut) -Seconds $Seconds
    $cases.Add((New-DqixRefusalCase 'F-07' 'damaged model input' $bad (Get-DqixRefusalFirstLine $run.Text) $run.Exit @('damaged', 'MDL0', 'invalid data', 'decode') @('MDL0', 'declares', 'InvalidData', 'damaged', '0-byte')))

    if ($SkipWorkspaceCases) {
        $cases.Add((New-DqixRefusalCase 'F-03' 'unreadable workspace pointer' '' '' '' @() @() $true 'no workspace cases'))
        $cases.Add((New-DqixRefusalCase 'F-02' 'cache is not private' '' '' '' @() @() $true 'no workspace cases'))
        return $cases
    }

    # F-03: a workspace pointer the current user may not read.
    $pointer = Get-ChildItem -LiteralPath $Workspace -Recurse -Filter 'prepared-workspace.json' -ErrorAction SilentlyContinue | Select-Object -First 1
    if (!$pointer) {
        $cases.Add((New-DqixRefusalCase 'F-03' 'unreadable workspace pointer' '' '' '' @() @() $true 'no prepared-workspace.json'))
    } else {
        & icacls $pointer.FullName /deny "${account}:(R)" | Out-Null
        try {
            $run = Invoke-DqixRefusalRun -Exe $Exe -Arguments @('-Workspace', $Workspace, '-SelfTest') -Seconds $Seconds
        } finally {
            & icacls $pointer.FullName /remove:d $account | Out-Null
        }
        $cases.Add((New-DqixRefusalCase 'F-03' 'unreadable workspace pointer' $pointer.FullName (Get-DqixRefusalFirstLine $run.Text) $run.Exit @('cannot read') @('denied', 'unreadable', 'cannot read')))
    }

    # F-02: a cache whose access rules are not private (the state a copy produces).
    $cache = Join-Path $Workspace 'startup-cache'
    if (!(Test-Path -LiteralPath $cache)) {
        $cases.Add((New-DqixRefusalCase 'F-02' 'cache is not private' '' '' '' @() @() $true 'no startup-cache'))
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
        $cases.Add((New-DqixRefusalCase 'F-02' 'cache is not private' $cache (Get-DqixRefusalFirstLine $run.Text) $run.Exit @('cache', 'startup-cache') @('private', 'owned', 'inherited') $false $note))
    }
    return $cases
}
