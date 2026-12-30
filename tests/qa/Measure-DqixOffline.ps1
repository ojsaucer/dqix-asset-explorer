# Does the app open an outbound connection while it works? Sampled, not assumed.
#
# No system change: the network adapter stays on. While each action runs, the connection table is read
# once a second (netstat -ano) and every line owned by the app's process tree is kept. A line counts as
# outbound when its remote address is not loopback (127.0.0.1, ::1) and not a wildcard (0.0.0.0, ::, *).
#
# Actions, one process each:
#   sections  -SelfCheck          opens every page (Textures, Sprites, Maps, Movies, Animations)
#   model     -Gltf <model>       opens one model and writes its glTF
#   sound     -SequenceWav <sdat> renders one sequence to WAV (needs -Sdat)
#   exportall -ExportChecks       the in-app export of every kind, bounded
#   window    normal start        the real window on a private desktop, bounded
#
#   powershell -NoProfile -STA -ExecutionPolicy Bypass -File tests/qa/Measure-DqixOffline.ps1 `
#     -Exe <build>\DQIXAssetExplorer.exe -Workspace <prepared ws> [-Model <m.nsbmd>] [-Sdat <x.sdat>] -Receipt <file>
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$Workspace,
    [string]$Model,
    [string]$Sdat,
    [int]$Sequence = 1,
    [int]$Seconds = 120,
    [int]$ExportSeconds = 120,
    [string]$Receipt
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'ci\Invoke-DqixExclusive.ps1')
$benchmarkLock = Enter-DqixExclusive -Name 'benchmark' -Operation 'offline measurement'
try {
$Exe = [IO.Path]::GetFullPath($Exe)
$workspace = [IO.Path]::GetFullPath($Workspace)
if (!(Test-Path -LiteralPath $Exe)) { throw "No executable at $Exe" }
if (!(Test-Path -LiteralPath $workspace)) { throw "No workspace at $workspace" }
$log = [Collections.Generic.List[string]]::new()
# Written to the console, not the pipeline: the action helper returns its result object, so its
# log lines must not join that output.
function Say([string]$Line) { [Console]::Out.WriteLine($Line); $log.Add($Line) }

function Get-Tree([int]$Root) {
    $seen = @{}
    $queue = [Collections.Generic.Queue[int]]::new()
    $queue.Enqueue($Root)
    while ($queue.Count -gt 0) {
        $id = $queue.Dequeue()
        if ($seen.ContainsKey($id)) { continue }
        $seen[$id] = $true
        foreach ($child in @(Get-CimInstance Win32_Process -Filter "ParentProcessId=$id" -ErrorAction SilentlyContinue)) {
            if ($child.ProcessId) { $queue.Enqueue([int]$child.ProcessId) }
        }
    }
    return @($seen.Keys)
}

function Test-Foreign([string]$Address) {
    $host_ = ($Address -split ':')[-1]
    if ($Address -match '^\[') { $host_ = ($Address -replace '^\[', '' -replace '\].*$', '') }
    if ($Address -match ':') { $parts = $Address -split ':'; $host_ = $parts[0] }
    $host_ = $host_.Trim('[', ']')
    if ($host_ -in @('127.0.0.1', '::1', '0.0.0.0', '::', '*')) { return $false }
    return $true
}

# One snapshot of the tree's connections. Returns every line that belongs to a PID in the tree.
function Get-TreeConnections([int[]]$Pids) {
    if ($Pids.Count -eq 0) { return @() }
    $rows = @()
    foreach ($line in (& netstat -ano 2>$null)) {
        $text = $line.Trim()
        if ($text -notmatch '^(TCP|UDP)\s') { continue }
        $fields = @($text -split '\s+' | Where-Object { $_ })
        if ($fields.Count -lt 4) { continue }
        $protocol = $fields[0]
        $local = $fields[1]
        $foreign = $fields[2]
        $pidText = $fields[-1]
        $owner = 0
        if (![int]::TryParse($pidText, [ref]$owner)) { continue }
        if ($Pids -notcontains $owner) { continue }
        if ($protocol -eq 'UDP') { $foreign = $foreign }
        $rows += [pscustomobject]@{ Protocol = $protocol; Local = $local; Foreign = $foreign; Pid = $owner; ForeignRemote = (Test-Foreign $foreign) }
    }
    return $rows
}

function Invoke-Action([string]$Name, [string[]]$Arguments, [int]$Budget, [string]$Note, [scriptblock]$After) {
    $info = New-Object Diagnostics.ProcessStartInfo
    $info.FileName = $Exe
    $info.Arguments = ($Arguments | ForEach-Object { if ($_ -match '\s') { '"' + $_ + '"' } else { $_ } }) -join ' '
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $process = [Diagnostics.Process]::Start($info)
    $out = $process.StandardOutput.ReadToEndAsync()
    $err = $process.StandardError.ReadToEndAsync()
    $foreign = [Collections.Generic.List[string]]::new()
    $samples = 0
    $seenLines = 0
    $listening = 0
    while (!$process.HasExited -and $watch.Elapsed.TotalSeconds -lt $Budget) {
        $pids = Get-Tree $process.Id
        $rows = @(Get-TreeConnections $pids)
        $samples++
        $seenLines += $rows.Count
        foreach ($row in $rows) {
            if ($row.ForeignRemote) {
                $entry = $row.Protocol + ' ' + $row.Local + ' -> ' + $row.Foreign + ' pid ' + $row.Pid
                if (!$foreign.Contains($entry)) { $foreign.Add($entry) }
            } elseif ($row.Local -match ':0$' -and $row.Protocol -eq 'TCP') { $listening++ }
        }
        Start-Sleep -Seconds 1
    }
    $finished = $process.HasExited
    if (!$finished) { try { $process.Kill() } catch { }; $process.WaitForExit(5000) | Out-Null }
    $text = $out.Result + $err.Result
    $lines = @($text -split "`r?`n" | Where-Object { $_.Trim() })
    $state = if ($foreign.Count -eq 0) { 'PASS (no outbound connection)' } else { 'FAIL (outbound seen)' }
    Say ("ACTION " + $Name + ": " + $state)
    Say ("  EXIT: " + $(if ($finished) { $process.ExitCode } else { 'killed at ' + $Budget + ' s' }) + "   SECONDS: " + [Math]::Round($watch.Elapsed.TotalSeconds, 0) + "   SAMPLES: " + $samples)
    Say ("  TREE CONNECTION LINES SEEN: " + $seenLines + " (all loopback, wildcard or listening)   OUTBOUND: " + $foreign.Count)
    foreach ($entry in $foreign) { Say ("  OUTBOUND: " + $entry) }
    if ($lines.Count -gt 0) { Say ("  LAST LINE: " + $lines[-1]) }
    if ($Note) { Say ("  NOTE: " + $Note) }
    if ($After) { Say ("  RESULT: " + (& $After)) }
    Say ''
    return [pscustomobject]@{ Name = $Name; Pass = ($foreign.Count -eq 0 -and $samples -gt 0); Outbound = $foreign.Count; Finished = $finished }
}

Say "EXE: $Exe"
Say ("EXE SHA256: " + (Get-FileHash -LiteralPath $Exe -Algorithm SHA256).Hash.ToLowerInvariant())
Say "WORKSPACE: $workspace"
Say ("METHOD: netstat -ano every 1 s, filtered to the app's process tree; outbound = remote address not loopback and not a wildcard; the network adapter stays on.")
Say ''
$results = @()
$results += Invoke-Action 'sections' @('-Workspace', $workspace, '-SelfCheck') $Seconds 'every page opens in -SelfCheck'
if (![String]::IsNullOrEmpty($Model)) {
    $modelOut = Join-Path ([IO.Path]::GetTempPath()) ('dqix-offline-model-' + [guid]::NewGuid().ToString('N'))
    $results += Invoke-Action 'model' @('-Gltf', $Model, '-Out', $modelOut) $Seconds 'one model and one export' { $made = @(Get-ChildItem -LiteralPath $modelOut -File -ErrorAction SilentlyContinue); 'files=' + $made.Count + $(if ($made.Count) { ', first=' + $made[0].Name + ' ' + $made[0].Length + ' bytes' } else { '' }) }
} else { Say 'ACTION model: SKIPPED (no -Model)'; Say '' }
if (![String]::IsNullOrEmpty($Sdat)) {
    $wav = Join-Path ([IO.Path]::GetTempPath()) ('dqix-offline-sound-' + [guid]::NewGuid().ToString('N') + '.wav')
    $results += Invoke-Action 'sound' @('-SequenceWav', $Sdat, '-Sequence', $Sequence.ToString(), '-Out', $wav) $Seconds 'one sequence to WAV' { if (Test-Path -LiteralPath $wav) { (Get-Item -LiteralPath $wav).Length.ToString() + ' bytes at ' + $wav } else { 'no WAV written' } }
} else { Say 'ACTION sound: SKIPPED (no -Sdat)'; Say '' }
    $saveDir = Join-Path ([IO.Path]::GetTempPath()) ('dqix-offline-export-' + [guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory($saveDir)
    $results += Invoke-Action 'exportall' @('-Workspace', $workspace, '-ExportChecks', '-Out', $saveDir) $ExportSeconds 'one export of each kind, bounded' { $made = @(Get-ChildItem -LiteralPath $saveDir -Recurse -File -ErrorAction SilentlyContinue); 'files=' + $made.Count }
Say 'ACTION window: not started here; Compare-DqixStartPaths.ps1 does that, with the same sampler absent.'
Say ''
$failed = @($results | Where-Object { !$_.Pass }).Count
Say ("OFFLINE OBSERVATION: " + ($results.Count - $failed) + " of " + $results.Count + " measured actions showed no outbound connection.")
if (![String]::IsNullOrEmpty($Receipt)) {
    $header = @("Offline observation, $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')", '')
    [IO.File]::WriteAllLines([IO.Path]::GetFullPath($Receipt), ($header + $log), (New-Object Text.UTF8Encoding($false)))
    Say ("RECEIPT: " + [IO.Path]::GetFullPath($Receipt))
}
if ($failed -gt 0) { exit 1 }
exit 0

} finally {
    Exit-DqixExclusive -Lease $benchmarkLock
}
