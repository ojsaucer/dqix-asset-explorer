# F-08: every refusal must name the path, what was done to it, and the reason.
#
# Four user-reachable refusals are produced with the real program and the words the user sees are
# printed. A case passes only when the sentence names all three parts. Nothing here is repaired by
# the script; the access rules it changes are put back in a finally block.
#
#   powershell -NoProfile -File tests/qa/Check-DqixRefusalWording.ps1 `
#     -Exe <build>\DQIXAssetExplorer.exe -Workspace <prepared ws> -Model tests\qa\synthetic\unit.nsbmd
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$Workspace,
    [string]$Model,
    [int]$BoundedSeconds = 90,
    [string]$Receipt
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Continue'
if ([String]::IsNullOrEmpty($Model)) {
    $candidate = Join-Path $PSScriptRoot 'synthetic\unit.nsbmd'
    if (Test-Path -LiteralPath $candidate) { $Model = $candidate }
}
if ([String]::IsNullOrEmpty($Model) -or !(Test-Path -LiteralPath $Model)) { throw 'A model is required for the export refusal cases.' }
$Exe = [IO.Path]::GetFullPath($Exe)
$workspace = [IO.Path]::GetFullPath($Workspace)
$account = "$env:USERDOMAIN\$env:USERNAME"
$root = Join-Path ([IO.Path]::GetTempPath()) ('dqix-refusals-' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($root)
$log = [Collections.Generic.List[string]]::new()
$failures = 0
function Say([string]$Line) { Write-Output $Line; $log.Add($Line) }

function Run-Bounded {
    param([string[]]$Arguments, [int]$Seconds = 0)
    $limit = if ($Seconds -gt 0) { $Seconds } else { $BoundedSeconds }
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
    if (-not $process.WaitForExit($limit * 1000)) { try { $process.Kill() } catch { }; return @{ Exit = 'timeout'; Text = ($out.Result + $err.Result) } }
    return @{ Exit = $process.ExitCode; Text = ($out.Result + $err.Result) }
}

function Sentence([string]$Text) {
    return (($Text -split "`r?`n" | Where-Object { $_.Trim() } | Select-Object -First 1) -join '').Trim()
}

# One case: print the words, judge the three parts, count the failure.
function Case([string]$Id, [string]$Name, [string]$Path, [string]$Text, [string]$ExitCode, [string[]]$ActionWords, [string[]]$ReasonWords) {
    $sentence = Sentence $Text
    $pathNamed = $sentence.Contains($Path) -or $sentence.Contains('"' + $Path + '"')
    $actionNamed = $false
    foreach ($word in $ActionWords) { if ($sentence -match $word) { $actionNamed = $true } }
    $reasonNamed = $false
    foreach ($word in $ReasonWords) { if ($sentence -match $word) { $reasonNamed = $true } }
    $verdict = if ($pathNamed -and $actionNamed -and $reasonNamed) { 'PASS' } else { 'FAIL' }
    if ($verdict -eq 'FAIL') { $script:failures++ }
    Say "CASE $Id $Name => $verdict"
    Say "  EXIT: $ExitCode"
    Say "  SENTENCE: $sentence"
    Say ("  NAMES PATH: " + $pathNamed + "   NAMES ACTION: " + $actionNamed + "   NAMES REASON: " + $reasonNamed)
}

Say "EXE: $Exe"
Say ("EXE SHA256: " + (Get-FileHash -LiteralPath $Exe -Algorithm SHA256).Hash.ToLowerInvariant())
Say "WORKSPACE: $workspace"
Say "MODEL: $Model"
Say ''

# F-05a: a folder the current user may not write.
$readonly = Join-Path $root 'readonly'
[void][IO.Directory]::CreateDirectory($readonly)
& icacls $readonly /deny "${account}:(OI)(CI)(W)" | Out-Null
$run = Run-Bounded @('-Gltf', $Model, '-Out', $readonly)
& icacls $readonly /remove:d $account | Out-Null
Case 'F-05a' 'read-only export destination' $readonly $run.Text $run.Exit @('write', 'read-only', 'holds it') @('read-only', 'denied', 'holds it')
Say ''

# F-05b: a folder that already holds the export.
$used = Join-Path $root 'used'
$null = Run-Bounded @('-Gltf', $Model, '-Out', $used)
$run = Run-Bounded @('-Gltf', $Model, '-Out', $used)
Case 'F-05b' 'used export destination' $used $run.Text $run.Exit @('holds files', 'already', 'cannot write') @('holds files', 'already', 'empty folder')
Say ''

# F-07: a model with 16 damaged bytes.
$bad = Join-Path $root 'damaged.nsbmd'
$bytes = [IO.File]::ReadAllBytes($Model)
for ($i = 32; $i -lt 48 -and $i -lt $bytes.Length; $i++) { $bytes[$i] = 0xDE }
[IO.File]::WriteAllBytes($bad, $bytes)
$badOut = Join-Path $root 'damaged-out'
$run = Run-Bounded @('-Gltf', $bad, '-Out', $badOut)
Case 'F-07' 'damaged model input' $bad $run.Text $run.Exit @('damaged', 'read', 'cannot use') @('MDL0', 'declares', 'InvalidData', 'damaged')
Say ''

# F-03: a workspace pointer the current user may not read.
$pointer = Get-ChildItem -LiteralPath $workspace -Recurse -Filter 'prepared-workspace.json' -ErrorAction SilentlyContinue | Select-Object -First 1
if (!$pointer) {
    Say 'CASE F-03 unreadable workspace pointer => SKIPPED :: no prepared-workspace.json'
} else {
    & icacls $pointer.FullName /deny "${account}:(R)" | Out-Null
    try {
        $run = Run-Bounded @('-Workspace', $workspace, '-SelfTest')
    } finally {
        & icacls $pointer.FullName /remove:d $account | Out-Null
    }
    Case 'F-03' 'unreadable workspace pointer' $pointer.FullName $run.Text $run.Exit @('read', 'write', 'cannot') @('denied', 'unreadable', 'access')
}
Say ''

# F-02: a cache whose access rules are not private, the same state a copy produces.
$cache = Join-Path $workspace 'startup-cache'
if (!(Test-Path -LiteralPath $cache)) {
    Say 'CASE F-02 cache is not private => SKIPPED :: no startup-cache folder'
} else {
    $before = (Get-Acl $cache).AreAccessRulesProtected
    & icacls $cache /inheritance:e | Out-Null
    try {
        $run = Run-Bounded @('-Workspace', $workspace, '-SelfTest')
    } finally {
        if ($before) { & icacls $cache /inheritance:r | Out-Null }
    }
    $after = (Get-Acl $cache).AreAccessRulesProtected
    Say ("CACHE RESTORED: protected=" + $after + " (was " + $before + ")")
    Case 'F-02' 'cache is not private' $cache $run.Text $run.Exit @('cache', 'private', 'cannot') @('private', 'owned', 'access', 'inherited')
}

Say ''
Say ("SUMMARY: " + (5 - $failures) + " of 5 cases meet the rule; $failures fail.")
if (![String]::IsNullOrEmpty($Receipt)) {
    $header = @("Refusal wording, $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')", '')
    [IO.File]::WriteAllLines([IO.Path]::GetFullPath($Receipt), ($header + $log), (New-Object Text.UTF8Encoding($false)))
    Say "RECEIPT: $([IO.Path]::GetFullPath($Receipt))"
}
if ($failures -gt 0) { exit 1 }
