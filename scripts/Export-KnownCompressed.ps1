<#
.SYNOPSIS
Exports known Nitro assets from the existing inventory in time-limited batches.
.DESCRIPTION
Decodes standard LZ10 on copies, groups sibling assets, and calls Apicula.
Completed groups are checkpointed; repeat the command to continue. Original
files are never modified. This does not audit full-game texture coverage.
#>
param([int]$MaxSeconds = 180)
$ErrorActionPreference = 'Stop'
$clock = [Diagnostics.Stopwatch]::StartNew()
$root = Join-Path $PSScriptRoot 'TEXTURE_COMPRESSED'
[IO.Directory]::CreateDirectory($root) | Out-Null
$lock = [IO.File]::Open("$root\run.lock", 'OpenOrCreate', 'ReadWrite', 'None')
try {
if (!('KnownNitroLz' -as [type])) {
    Add-Type @'
using System;
using System.IO;
public static class KnownNitroLz {
    public static byte[] Decode(byte[] input) {
        if (input.Length < 4 || input[0] != 0x10)
            throw new InvalidDataException("Not standard LZ10.");
        int length = input[1] | input[2] << 8 | input[3] << 16;
        if (length < 16 || length > 128 * 1024 * 1024)
            throw new InvalidDataException("Invalid LZ10 output length.");
        byte[] output = new byte[length];
        int src = 4, dst = 0;
        while (dst < length) {
            if (src >= input.Length) throw new InvalidDataException("Truncated flags.");
            int flags = input[src++];
            for (int bit = 7; bit >= 0 && dst < length; bit--) {
                if ((flags & (1 << bit)) == 0) {
                    if (src >= input.Length) throw new InvalidDataException("Truncated literal.");
                    output[dst++] = input[src++];
                } else {
                    if (src + 1 >= input.Length) throw new InvalidDataException("Truncated backreference.");
                    int a = input[src++], b = input[src++];
                    int count = (a >> 4) + 3, distance = ((a & 15) << 8 | b) + 1;
                    if (distance > dst || count > length - dst)
                        throw new InvalidDataException("Invalid backreference.");
                    for (int i = 0; i < count; i++) {
                        output[dst] = output[dst - distance]; dst++;
                    }
                }
            }
        }
        return output;
    }
}
'@
}
$rows = @(Import-Csv -LiteralPath "$PSScriptRoot\TEXTURE_EXPORT\files.csv" |
    Where-Object { $_.Extension -in @('.nsbmd', '.nsbtx', '.nsbtp', '.nsbta') })
$groups = @($rows | Group-Object Parent | Where-Object {
    @($_.Group | Where-Object { $_.Status -eq 'unresolved' -and $_.Extension -in @('.nsbmd','.nsbtx') }).Count -gt 0
} | Sort-Object Name)
$report = "$root\conversions.csv"
$done = @{}
if (Test-Path -LiteralPath $report) {
    Import-Csv -LiteralPath $report | ForEach-Object { $done[$_.Group] = $true }
}
$tool = Join-Path $PSScriptRoot '..\apicula-latest-windows\apicula.exe'
$attempted = 0
foreach ($group in $groups) {
    if ($done.ContainsKey($group.Name)) { continue }
    if ($clock.Elapsed.TotalSeconds -ge $MaxSeconds) { break }
    $id = $group.Name
    $work = "$root\$id"
    [IO.Directory]::CreateDirectory("$work\input") | Out-Null
    $record = [pscustomobject]@{
        Group = $id; Source = $group.Group[0].Source; PNGs = 0
        Status = ''; Detail = ''; Output = "$work\png"
    }
    try {
        foreach ($file in $group.Group) {
            $bytes = [IO.File]::ReadAllBytes($file.Path)
            if ($file.Status -eq 'unresolved') { $bytes = [KnownNitroLz]::Decode($bytes) }
            $magic = [Text.Encoding]::ASCII.GetString($bytes, 0, 4)
            if ($magic -notin @('BMD0','BTX0','BTP0','BTA0')) {
                throw "Unexpected decoded signature $magic in $($file.Source)"
            }
            $target = Join-Path "$work\input" ($file.Id + $file.Extension)
            [IO.File]::WriteAllBytes($target, $bytes)
        }
        $start = [Diagnostics.ProcessStartInfo]::new()
        $start.FileName = $tool
        $start.Arguments = 'convert "' + "$work\input" + '" --more-textures -o "' + "$work\png" + '" --overwrite'
        $start.UseShellExecute = $false
        $start.CreateNoWindow = $true
        $start.RedirectStandardOutput = $true
        $start.RedirectStandardError = $true
        $process = [Diagnostics.Process]::new()
        $process.StartInfo = $start
        $null = $process.Start()
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        try {
            $remaining = [Math]::Max(1, [Math]::Min(30, $MaxSeconds - $clock.Elapsed.TotalSeconds))
            if (!$process.WaitForExit([int]($remaining * 1000))) {
                $process.Kill()
                $process.WaitForExit()
                throw 'Conversion exceeded batch time allowance.'
            }
            $process.WaitForExit()
            [IO.File]::WriteAllText("$work\stdout.log", $stdout.Result)
            [IO.File]::WriteAllText("$work\stderr.log", $stderr.Result)
            if ($process.ExitCode -ne 0) { throw "Apicula exited with $($process.ExitCode)." }
        }
        finally { $process.Dispose() }
        $record.PNGs = @(Get-ChildItem -LiteralPath "$work\png" -Filter '*.png' -File -ErrorAction SilentlyContinue).Count
        $log = [IO.File]::ReadAllText("$work\stderr.log")
        if ($log -match '\[ERROR\]|still unextracted') {
            $record.Status = 'needs-review'
            $record.Detail = 'See stderr.log; some images may be missing.'
        } else {
            $record.Status = 'exported'
            $record.Detail = 'Known Nitro conversion; no full-coverage claim.'
        }
    }
    catch {
        $record.Status = 'failed'
        $record.Detail = $_.Exception.Message
        Write-Warning "$id : $($record.Detail)"
    }
    $record | Export-Csv -LiteralPath $report -NoTypeInformation -Append -Encoding UTF8
    $done[$id] = $true
    $attempted++
    if (($attempted % 50) -eq 0) { Write-Host "Processed $attempted groups this batch." }
}
$results = @()
if (Test-Path -LiteralPath $report) { $results = @(Import-Csv -LiteralPath $report) }
$total = 0
foreach ($result in $results) { $total += [int]$result.PNGs }
$summary = [ordered]@{
    KnownGroups = $groups.Count; AttemptedGroups = $done.Count
    RemainingGroups = $groups.Count - $done.Count; PNGs = $total
    FailedGroups = @($results | Where-Object Status -eq 'failed').Count
    Seconds = [Math]::Round($clock.Elapsed.TotalSeconds, 1)
    NextCommand = '.\Export-KnownCompressed.ps1 -MaxSeconds 180'
}
$summary | ConvertTo-Json | Set-Content -LiteralPath "$root\summary.json" -Encoding UTF8
$summary | Format-List
}
finally { $lock.Dispose() }
