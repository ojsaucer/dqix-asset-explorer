<#
.SYNOPSIS
Extracts DQIX archives and exports supported Nitro textures without changing inputs.
.DESCRIPTION
Creates a new output directory, source/provenance manifests, tool logs, and PNGs.
Unrecognized assets and incomplete conversions are explicitly reported. This is
not a claim that every DQIX graphics format is supported.
.EXAMPLE
.\Export-DqixTextures.ps1
.EXAMPLE
.\Export-DqixTextures.ps1 -InputPath .\UNPACKED\data\data\chara_sub -OutputPath .\TEXTURE_SAMPLE
.EXAMPLE
.\Export-DqixTextures.ps1 -Resume
#>
[CmdletBinding()]
param(
    [string]$InputPath,
    [string]$OutputPath,
    [string]$FileFilter = '*',
    [switch]$Resume,
    [string]$RomPath,
    [string]$Workspace,
    [switch]$SkipConversions,
    [string[]]$AreaCodes = @(),
    [Threading.CancellationToken]$CancellationToken = [Threading.CancellationToken]::None
)
# [CmdletBinding()] leaves $PSScriptRoot empty in param() defaults under -File.
# ROM-only path: extract the ROM into a managed workspace first.
if ($RomPath) {
    $extractScript = Join-Path $PSScriptRoot 'Extract-DqixRom.ps1'
    if (!(Test-Path -LiteralPath $extractScript)) { throw "Missing extractor: $extractScript" }
    if (!$Workspace) { $Workspace = Join-Path $env:LOCALAPPDATA 'DqixViewer' }
    Write-Host "Extracting ROM to managed workspace..."
    $import = & $extractScript -RomPath $RomPath -Workspace $Workspace -CancellationToken $CancellationToken
    $extracted = $import.InputDirectory
    if (!(Test-Path -LiteralPath $extracted)) { throw "Extraction did not produce $extracted" }
    if (!$InputPath) { $InputPath = $extracted }
}
if(!$InputPath){$InputPath=(Join-Path $PSScriptRoot 'UNPACKED\data')}
if(!$OutputPath){$OutputPath=(Join-Path $PSScriptRoot 'TEXTURE_EXPORT')}

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\DqixFileSafety.ps1"
$inputRoot = (Get-DqixLocalPath ((Resolve-Path -LiteralPath $InputPath).Path)).TrimEnd('\')
$outputRoot = Get-DqixLocalPath $OutputPath
if ((Test-Path -LiteralPath $outputRoot) -and !$Resume) {
    throw "Output already exists. Choose a new -OutputPath: $outputRoot"
}
if ($Resume -and (!(Test-Path -LiteralPath "$outputRoot\files.csv") -or
    (Test-Path -LiteralPath "$outputRoot\conversions.csv"))) {
    throw 'Resume requires an interrupted archive pass with files.csv and no conversions.csv.'
}
if ((Test-DqixInside $outputRoot $inputRoot) -or (Test-DqixInside $inputRoot $outputRoot)) {
    throw 'Output must not overlap the input directory.'
}
$apicula = Join-Path $PSScriptRoot '..\apicula-latest-windows\apicula.exe'
if (!$SkipConversions) { & "$PSScriptRoot\Verify-DqixDependencies.ps1" -Workspace (Split-Path -Parent $PSScriptRoot) }
$selectedAreaCodes = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($areaCode in $AreaCodes) {
    $areaCode = ([string]$areaCode).Trim()
    if ($areaCode -notmatch '^[A-Z0-9]{3}$') { throw "Area code must be exactly three ASCII letters/digits: $areaCode" }
    if (!$selectedAreaCodes.Add($areaCode)) { throw "Area code is repeated: $areaCode" }
}
if ($Resume -and $selectedAreaCodes.Count -gt 0) { throw 'Area-filtered export cannot resume a previous full or differently filtered export.' }
if (!('DqixArchiveExtraction' -as [type])) {
    Add-Type -Path @('DqixAssetContainers.cs','DqixGpcVerifier.cs','DqixExportRules.cs','DqixGp2Extractor.cs','DqixArchiveExtraction.cs','DqixLzDecompressor.cs' | ForEach-Object { $(if (Test-Path -LiteralPath (Join-Path (Split-Path -Parent $PSScriptRoot) $_) -PathType Leaf) { Join-Path (Split-Path -Parent $PSScriptRoot) $_ } elseif (Test-Path -LiteralPath (Join-Path $PSScriptRoot $_) -PathType Leaf) { Join-Path $PSScriptRoot $_ } else { $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path (Split-Path -Parent $PSScriptRoot) 'src\DqixDesktop') -Recurse -File -Filter $_ -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path (Split-Path -Parent $PSScriptRoot) 'data') -File -Filter $_ -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $PSScriptRoot $_ } }) })
}
foreach ($directory in @($outputRoot, "$outputRoot\assets", "$outputRoot\textures", "$outputRoot\logs")) {
    [IO.Directory]::CreateDirectory($directory) | Out-Null
}
$runLock = [IO.File]::Open("$outputRoot\export.lock", [IO.FileMode]::OpenOrCreate,
    [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
$csvWriters = @{}
try {

$queue = [Collections.Generic.Queue[object]]::new()
$records = [Collections.Generic.List[object]]::new()
$conversions = [Collections.Generic.List[object]]::new()
$seen = @{}
$groups = @{}
$sha = [Security.Cryptography.SHA256]::Create()
$manifest = "$outputRoot\files.csv"
$issues = "$outputRoot\unresolved.csv"
$conversionManifest = "$outputRoot\conversions.csv"
$sequence = 0
$completedPaths = @{}
$retryRecords = [Collections.Generic.List[object]]::new()

function Invoke-LoggedTool {
    param([string]$Executable, [string[]]$Arguments, [string]$WorkingDirectory, [string]$LogPath)
    # Redirect streams to files: Windows PowerShell otherwise treats native stderr
    # as a terminating error even when the program is merely printing diagnostics.
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $Executable
    $start.Arguments = ($Arguments | ForEach-Object {
        if ($_ -match '"') { throw 'A tool argument contains an unsupported quote.' }
        '"' + $_ + '"'
    }) -join ' '
    $start.WorkingDirectory = $WorkingDirectory
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $start
    try {
        if (!$process.Start()) { throw "Could not start $Executable" }
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        $clock = [Diagnostics.Stopwatch]::StartNew()
        while (!$process.WaitForExit(100)) {
            if ($CancellationToken.IsCancellationRequested) { $process.Kill(); $process.WaitForExit(); $CancellationToken.ThrowIfCancellationRequested() }
            if ($clock.Elapsed.TotalSeconds -lt 120) { continue }
            $process.Kill()
            $process.WaitForExit()
            $message = $stdout.Result + "`r`n" + $stderr.Result + "`r`nTIMEOUT after 120 seconds."
            [IO.File]::WriteAllText($LogPath, $message)
            throw "Tool timed out; see $LogPath"
        }
        $message = $stdout.Result + "`r`n" + $stderr.Result
        [IO.File]::WriteAllText($LogPath, $message)
        if ($process.ExitCode -ne 0) {
            throw "Tool exited with code $($process.ExitCode); see $LogPath"
        }
        return $message
    }
    finally {
        $process.Dispose()
    }
}

function Save-Record {
    param([object]$Record)
    $records.Add($Record)
    Write-CsvRow $manifest $Record
    if ($Record.Status -in @('unresolved', 'failed')) {
        Write-CsvRow $issues $Record
    }
}

function Write-CsvRow {
    param([string]$Path, [object]$Record)
    # Reopening Export-Csv per asset is expensive on Windows. AutoFlush keeps
    # checkpoints durable while retaining one writer per report.
    if (!$csvWriters.ContainsKey($Path)) {
        $hasHeader = (Test-Path -LiteralPath $Path) -and (Get-Item -LiteralPath $Path).Length -gt 0
        $writer = [IO.StreamWriter]::new($Path, $true, [Text.UTF8Encoding]::new($true))
        $writer.AutoFlush = $true
        $csvWriters[$Path] = $writer
        if (!$hasHeader) {
            $writer.WriteLine('"' + ($Record.PSObject.Properties.Name -join '","') + '"')
        }
    }
    $fields = foreach ($property in $Record.PSObject.Properties) {
        '"' + ([string]$property.Value).Replace('"', '""') + '"'
    }
    $csvWriters[$Path].WriteLine(($fields -join ','))
}

function Add-NitroInput {
    param([string]$Group, [string]$Path, [string]$Signature)
    if (!$groups.ContainsKey($Group)) {
        $groups[$Group] = [Collections.Generic.List[object]]::new()
    }
    $groups[$Group].Add([pscustomobject]@{ Path = $Path; Signature = $Signature })
}

function Get-AreaCodeFromRootPath([string]$RelativePath) {
    if ($RelativePath -match '^data\\map\\([A-Z0-9]{3})[^\\]*\.(?:ambl|amdj|mse)$') { return $Matches[1] }
    return ''
}

function Get-ArchiveDedupKey([string]$Hash, [string]$Group) {
    if ($selectedAreaCodes.Count -gt 0 -and $Group -like 'area:*') { return $Group + '|' + $Hash }
    return $Hash
}

function Expand-Gpc1 {
    param([byte[]]$Bytes, [string]$Destination)
    if ($Bytes.Length -lt 20) { throw 'Truncated GPC1 header.' }
    $count = [BitConverter]::ToUInt16($Bytes, 4) -band 0xFFF
    $table = [BitConverter]::ToUInt16($Bytes, 6) * 4
    $names = [BitConverter]::ToUInt16($Bytes, 8) * 4
    $data = [BitConverter]::ToUInt16($Bytes, 10) * 4
    if ($table -lt 20 -or $names -lt $table + 12 * $count -or $data -lt $names -or $data -gt $Bytes.Length) {
        throw 'Invalid GPC1 table boundaries.'
    }
    $entries = for ($i = 0; $i -lt $count; $i++) {
        [pscustomobject]@{
            Offset = $data + 4 * ([BitConverter]::ToUInt32($Bytes, $table + 12 * $i + 4) -band 0xFFFFFF)
            Size = [BitConverter]::ToUInt32($Bytes, $table + 12 * $i + 8) -band 0xFFFFFF
        }
    }
    $position = $names
    $lastEnd = $data
    $usedNames = @{}
    [IO.Directory]::CreateDirectory($Destination) | Out-Null
    # GPC1 uses raw entries. Names follow physical file order, not CRC table order.
    foreach ($entry in ($entries | Sort-Object Offset)) {
        $end = $position
        while ($end -lt $data -and $Bytes[$end] -ne 0) { $end++ }
        if ($end -eq $position -or $end -ge $data) { throw 'Invalid GPC1 filename table.' }
        $name = [Text.Encoding]::ASCII.GetString($Bytes, $position, $end - $position)
        $position = $end + 1
        if ($name -in @('.', '..') -or $name.IndexOfAny([IO.Path]::GetInvalidFileNameChars()) -ge 0 -or $usedNames.ContainsKey($name)) {
            throw "Unsafe or duplicate GPC1 filename: $name"
        }
        if ($entry.Offset -lt $lastEnd -or $entry.Size -gt $Bytes.Length - $entry.Offset) {
            throw "Invalid or overlapping GPC1 member bounds: $name"
        }
        $usedNames[$name] = $true
        $payload = [byte[]]::new($entry.Size)
        [Buffer]::BlockCopy($Bytes, $entry.Offset, $payload, 0, $entry.Size)
        [IO.File]::WriteAllBytes((Join-Path $Destination $name), $payload)
        $lastEnd = $entry.Offset + $entry.Size
    }
}

function Get-NarcNamingIssue {
    param([byte[]]$Bytes)
    if ($Bytes.Length -lt 28) { throw 'Truncated NARC header.' }
    $fat = [BitConverter]::ToUInt16($Bytes, 12)
    if ($fat -gt $Bytes.Length - 8) { throw 'Invalid NARC FAT offset.' }
    $fnt = [long]$fat + [BitConverter]::ToUInt32($Bytes, $fat + 4)
    if ($fnt -gt $Bytes.Length - 16) { throw 'Invalid NARC filename table offset.' }
    $size = [BitConverter]::ToUInt32($Bytes, $fnt + 4)
    if ($size -lt 16 -or $size -gt $Bytes.Length - $fnt) { throw 'Invalid NARC filename table size.' }
    if ($size -eq 16 -or [BitConverter]::ToUInt32($Bytes, $fnt + 8) -eq 4) { return '' }
    $directories = [BitConverter]::ToUInt16($Bytes, $fnt + 14)
    $position = $fnt + 8 + 8 * $directories
    $limit = $fnt + $size
    for ($directory = 0; $directory -lt $directories; $directory++) {
        while ($true) {
            if ($position -ge $limit) { throw 'Truncated NARC filename entries.' }
            $tag = $Bytes[$position++]
            if ($tag -eq 0) { break }
            $length = $tag -band 127
            if ($length -eq 0 -or $position + $length -gt $limit) { throw 'Invalid NARC filename length.' }
            $name = [Text.Encoding]::ASCII.GetString($Bytes, $position, $length)
            $position += $length
            if (($tag -band 128) -ne 0) { $position += 2 }
            if ($name -in @('.', '..') -or $name.IndexOfAny([IO.Path]::GetInvalidFileNameChars()) -ge 0 -or
                $name -match '^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\.|$)') {
                return "Embedded name is not a safe Windows path component: $name"
            }
        }
    }
    return ''
}

if ($Resume) {
    foreach ($record in (Import-Csv -LiteralPath $manifest)) {
        if (!$record.Id -or !$record.Path -or !$record.Status) {
            throw 'Checkpoint contains an incomplete row; inspect files.csv before resuming.'
        }
        if (!$record.Parent -and !$record.Path.StartsWith($inputRoot + '\', [StringComparison]::OrdinalIgnoreCase)) {
            throw 'Checkpoint input directory does not match -InputPath.'
        }
        $sequence = [Math]::Max($sequence, [int]$record.Id.Substring(1))
        if ($record.Status -eq 'failed') {
            $retryRecords.Add($record)
            continue
        }
        $records.Add($record)
        $completedPaths[$record.Path] = $true
        if ($record.Status -eq 'archive-extracted') {
            $seen[$record.SHA256] = $record.Id
        }
        elseif ($record.Status -eq 'nitro-input') {
            Add-NitroInput $record.Detail $record.Path $record.Signature
        }
    }
    if ($retryRecords.Count -gt 0) {
        $retryRecords | Export-Csv -LiteralPath "$outputRoot\retry-history.csv" -NoTypeInformation -Append -Encoding UTF8
        $header = '"' + ($retryRecords[0].PSObject.Properties.Name -join '","') + '"' + "`r`n"
        [IO.File]::WriteAllText($manifest, $header, [Text.UTF8Encoding]::new($true))
        $records | Export-Csv -LiteralPath $manifest -NoTypeInformation -Append -Encoding UTF8
        [IO.File]::WriteAllText($issues, $header, [Text.UTF8Encoding]::new($true))
        $records | Where-Object Status -eq 'unresolved' |
            Export-Csv -LiteralPath $issues -NoTypeInformation -Append -Encoding UTF8
        Write-Host "Requeuing $($retryRecords.Count) failed inputs; prior errors retained in retry-history.csv."
    }
}
$rootFiles = @(Get-ChildItem -LiteralPath $inputRoot -File -Recurse -Filter $FileFilter | Sort-Object FullName)
if ($selectedAreaCodes.Count -gt 0) {
    $rootFiles = @($rootFiles | Where-Object {
        $relative = $_.FullName.Substring($inputRoot.Length + 1).Replace('/', '\\')
        $area = Get-AreaCodeFromRootPath $relative
        $area -and $selectedAreaCodes.Contains($area)
    })
}
$rootFiles | Where-Object { !$completedPaths.ContainsKey($_.FullName) } | ForEach-Object {
    $relative = $_.FullName.Substring($inputRoot.Length + 1)
    $area = Get-AreaCodeFromRootPath $relative
    $group = if ($selectedAreaCodes.Count -gt 0 -and $area) { 'area:' + $area } else { 'root:' + $_.DirectoryName.Substring($inputRoot.Length) }
    $queue.Enqueue([pscustomobject]@{
        Path = $_.FullName; Source = $relative; Parent = ''; Depth = 0
        Group = $group
    })
}
$rootCount = $rootFiles.Count
if ($Resume) {
    foreach ($record in @($records | Where-Object Status -eq 'archive-extracted')) {
        $childRoot = "$outputRoot\assets\$($record.Id)\files"
        if ($record.Signature -eq 'GPC2') { $childRoot = "$outputRoot\assets\$($record.Id)\export" }
        foreach ($child in (Get-ChildItem -LiteralPath $childRoot -Recurse -File | Sort-Object FullName)) {
            if ($completedPaths.ContainsKey($child.FullName)) { continue }
            $queue.Enqueue([pscustomobject]@{
                Path = $child.FullName
                Source = $record.Source + ' > ' + $child.FullName.Substring($childRoot.Length + 1)
                Parent = $record.Id
                Depth = @($record.Source -split ' > ').Count
                Group = $record.Id
            })
        }
    }
    foreach ($record in @($records | Where-Object Status -eq 'compressed-expanded')) {
        $gp1 = $record.Extension -eq '.gp1'
        $path = if ($gp1) { "$outputRoot\assets\$($record.Id)\source.gp1.dcmp" } else { "$outputRoot\assets\$($record.Id)\decoded$($record.Extension)" }
        if (!$completedPaths.ContainsKey($path)) {
            $sourceSuffix = if ($gp1) { 'decompressed.gpc1' } else { 'decoded' + $record.Extension }
            $group = if ($gp1) { $record.Id } elseif ($record.Parent) { $record.Parent } else { 'root:' + [IO.Path]::GetDirectoryName($record.Path).Substring($inputRoot.Length) }
            $queue.Enqueue([pscustomobject]@{
                Path = $path; Source = $record.Source + ' > ' + $sourceSuffix
                Parent = $record.Id; Depth = @($record.Source -split ' > ').Count; Group = $group
            })
        }
    }
    Write-Host "Resuming after $($records.Count) recorded files."
}
Write-Host "Inspecting $rootCount source files. Originals will not be changed."

try {
    while ($queue.Count -gt 0) {
        $CancellationToken.ThrowIfCancellationRequested()
        $item = $queue.Dequeue()
        $sequence++
        $id = 'a{0:D6}' -f $sequence
        $record = [pscustomobject][ordered]@{
            Id = $id; Parent = $item.Parent; Source = $item.Source; Path = $item.Path
            Signature = ''; Extension = [IO.Path]::GetExtension($item.Path).ToLowerInvariant()
            Bytes = 0; SHA256 = ''; Status = ''; CanonicalId = ''; Detail = ''
        }
        try {
            $bytes = [IO.File]::ReadAllBytes($item.Path)
            $record.Bytes = $bytes.Length
            $record.SHA256 = [BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-', '')
            if ($bytes.Length -ge 4) {
                $record.Signature = [Text.Encoding]::ASCII.GetString($bytes, 0, 4) -replace '[^\x20-\x7E]', '.'
            }
            $signature = $record.Signature
            # Keep sibling models and palettes together even when identical files
            # occur elsewhere. Only whole archives are deduplicated.
            if ($signature -in @('BMD0', 'BTX0', 'BTP0', 'BTA0')) {
                Add-NitroInput $item.Group $item.Path $signature
                $record.Status = 'nitro-input'
                $record.Detail = $item.Group
            }
            elseif ($signature -in @('NARC', 'GPC2', 'GPC1')) {
                $dedupeKey = Get-ArchiveDedupKey $record.SHA256 $item.Group
                if ($seen.ContainsKey($dedupeKey)) {
                    $record.Status = 'duplicate-archive'
                    $record.CanonicalId = $seen[$dedupeKey]
                }
                else {
                    if ($item.Depth -ge 16) { throw 'Archive nesting limit reached (16).' }
                    $work = "$outputRoot\assets\$id"
                    if (Test-Path -LiteralPath $work) {
                        Move-Item -LiteralPath $work -Destination ($work + '.interrupted-' + [DateTime]::UtcNow.Ticks)
                    }
                    [IO.Directory]::CreateDirectory($work) | Out-Null
                    if ($signature -eq 'NARC') {
                        if ($bytes.Length -lt 28) { throw 'Truncated NARC header.' }
                        $expected = [BitConverter]::ToUInt16($bytes, 24)
                        $nativeNames = [DqixArchiveExtraction]::ExtractNarc($bytes, "$work\files")
                        [IO.File]::WriteAllText("$outputRoot\logs\$id.log",
                            "Extracted with bounded managed NARC reader. Native filenames preserved=$nativeNames. Numbered fallback identities retain exact FAT indexes; original names remain in the unchanged archive.")
                        $childRoot = "$work\files"
                    }
                    elseif ($signature -eq 'GPC2') {
                        if ($bytes.Length -lt 20) { throw 'Truncated GPC2 header.' }
                        $expected = [BitConverter]::ToUInt16($bytes, 4) -band 0xFFF
                        [DqixArchiveExtraction]::ExtractGpc($bytes, "$work\export")
                        [IO.File]::WriteAllText("$outputRoot\logs\$id.log", 'Extracted with verified managed GPC reader.')
                        $childRoot = "$work\export"
                    }
                    else {
                        if ($bytes.Length -lt 20) { throw 'Truncated GPC1 header.' }
                        $expected = [BitConverter]::ToUInt16($bytes, 4) -band 0xFFF
                        $childRoot = "$work\files"
                        [DqixArchiveExtraction]::ExtractGpc($bytes, $childRoot)
                        [IO.File]::WriteAllText("$outputRoot\logs\$id.log", 'Extracted GPC1 members with verified bounds, CRCs and CP932 names.')
                    }
                    $children = @()
                    if (Test-Path -LiteralPath $childRoot) {
                        $children = @(Get-ChildItem -LiteralPath $childRoot -File -Recurse | Sort-Object FullName)
                    }
                    if ($children.Count -ne $expected) {
                        throw "Archive entry count mismatch: expected $expected, extracted $($children.Count)."
                    }
                    foreach ($child in $children) {
                        $relative = $child.FullName.Substring($childRoot.Length + 1)
                        $queue.Enqueue([pscustomobject]@{
                            Path = $child.FullName; Source = $item.Source + ' > ' + $relative
                            Parent = $id; Depth = $item.Depth + 1; Group = $(if ($item.Group -like 'area:*') { $item.Group } else { $id })
                        })
                    }
                    $seen[$dedupeKey] = $id
                    $record.Status = 'archive-extracted'
                    $record.Detail = "$expected entries"
                    if ($signature -eq 'NARC' -and !$nativeNames) { $record.Detail += '; numbered-fallback: absent or unsafe native names; no filename semantics claimed' }
                }
            }
            elseif ($record.Extension -eq '.gp1') {
                if ($bytes.Length -lt 4) { throw 'Truncated packed GP1 header.' }
                $header = [BitConverter]::ToUInt32($bytes, 0)
                $method = $header -band 7
                $length = $header -shr 3
                if ($method -lt 1 -or $method -gt 4 -or $length -eq 0 -or $length -gt 128MB) {
                    throw 'Unsupported packed GP1 compression header.'
                }
                if ($item.Depth -ge 16) { throw 'Archive nesting limit reached (16).' }
                $work = "$outputRoot\assets\$id"
                if (Test-Path -LiteralPath $work) {
                    Move-Item -LiteralPath $work -Destination ($work + '.interrupted-' + [DateTime]::UtcNow.Ticks)
                }
                [IO.Directory]::CreateDirectory($work) | Out-Null
                $copy = "$work\source.gp1"
                [IO.File]::Copy($item.Path, $copy, $false)
                $decoded = [DqixGpcVerifier]::Decode($bytes).Data
                [IO.File]::WriteAllBytes($copy + '.dcmp', $decoded)
                if ($decoded.Length -ne $length -or $decoded.Length -lt 4 -or
                    [Text.Encoding]::ASCII.GetString($decoded, 0, 4) -ne 'GPC1') {
                    throw 'Packed GP1 decompression did not produce the expected GPC1 and length.'
                }
                $queue.Enqueue([pscustomobject]@{
                    Path = $copy + '.dcmp'; Source = $item.Source + ' > decompressed.gpc1'
                    Parent = $id; Depth = $item.Depth + 1; Group = $(if ($item.Group -like 'area:*') { $item.Group } else { $id })
                })
                $record.Status = 'compressed-expanded'
                $record.Detail = 'Decompressed GPC1 on a copy; queued for structural extraction.'
            }
            elseif ($bytes.Length -ge 4 -and $bytes[0] -in @(0x10,0x11) -and
                $record.Extension -in @('.nsbmd','.nsbtx','.nsbtp','.nsbta','.nsbca','.cchr','.cmot')) {
                if ($item.Depth -ge 16) { throw 'Compression nesting limit reached.' }
                $decoded = [DqixLzDecompressor]::Decompress($bytes)
                $work = "$outputRoot\assets\$id"
                [void][IO.Directory]::CreateDirectory($work)
                $path = Join-Path $work ('decoded' + $record.Extension)
                [IO.File]::WriteAllBytes($path, $decoded)
                $queue.Enqueue([pscustomobject]@{Path=$path;Source=$item.Source+' > decoded'+$record.Extension;Parent=$id;Depth=$item.Depth+1;Group=$item.Group})
                $record.Status = 'compressed-expanded'
                $record.Detail = 'Managed Nitro LZ10/LZ11 decode; original retained.'
            }
            elseif ($signature -in @('BCA0', 'BMA0', 'BVA0')) {
                $record.Status = 'animation-data'
                $record.Detail = 'Not a pixel texture; retained for reference.'
            }
            elseif ($record.Extension -in @('.sdat', '.sadl', '.mods')) {
                $record.Status = 'audio-video'
                $record.Detail = 'Audio/video is outside static texture export.'
            }
            else {
                $record.Status = 'unresolved'
                $record.Detail = 'Not decoded; may be graphics, compressed data, or non-image game data.'
            }
        }
        catch {
            $CancellationToken.ThrowIfCancellationRequested()
            $record.Status = 'failed'
            $record.Detail = $_.Exception.Message
            Write-Warning "$($item.Source): $($record.Detail)"
        }
        Save-Record $record
        if (($sequence % 500) -eq 0) {
            Write-Host "Inspected $sequence files; $($queue.Count) queued; $($groups.Count) Nitro groups."
        }
    }
}
finally {
    $sha.Dispose()
}

$groupNumber = 0
foreach ($group in @($groups.Keys | Sort-Object | Where-Object { !$SkipConversions })) {
    $CancellationToken.ThrowIfCancellationRequested()
    $inputs = $groups[$group]
    if (@($inputs | Where-Object { $_.Signature -in @('BMD0', 'BTX0') }).Count -eq 0) {
        continue
    }
    $groupNumber++
    $groupId = 'g{0:D6}' -f $groupNumber
    $destination = "$outputRoot\textures\$groupId"
    $conversion = [pscustomobject][ordered]@{
        Id = $groupId; Group = $group; Inputs = ($inputs.Path -join '|')
        Output = $destination; TextureDefinitions = 0; PNGs = 0; Status = ''; Detail = ''
    }
    try {
        # A staging directory avoids Windows command-line length limits and keeps
        # unsupported animation/config files away from Apicula's parser.
        $staging = "$outputRoot\assets\$groupId"
        [IO.Directory]::CreateDirectory($staging) | Out-Null
        $index = 0
        foreach ($entry in $inputs) {
            $index++
            $name = '{0:D5}_{1}' -f $index, [IO.Path]::GetFileName($entry.Path)
            [IO.File]::Copy($entry.Path, (Join-Path $staging $name), $false)
        }
        $message = Invoke-LoggedTool $apicula @('convert', $staging, '--more-textures', '-o', $destination) $outputRoot "$outputRoot\logs\$groupId.log"
        $pngs = @()
        if (Test-Path -LiteralPath $destination) {
            $pngs = @(Get-ChildItem -LiteralPath $destination -File -Filter '*.png')
        }
        $conversion.PNGs = $pngs.Count
        if ($message -match 'Got \d+ models?, (\d+) textures?') {
            $conversion.TextureDefinitions = [int]$Matches[1]
        }
        else {
            throw 'Apicula did not report an input texture count; inspect its log.'
        }
        if ($message -match '\[ERROR\]|\[WARN\]|still unextracted' -or $conversion.PNGs -lt $conversion.TextureDefinitions) {
            $conversion.Status = 'needs-review'
            $conversion.Detail = 'Errors, warnings, or possibly unexported texture definitions; inspect log.'
        }
        elseif ($conversion.TextureDefinitions -eq 0) {
            $conversion.Status = 'no-textures'
            $conversion.Detail = 'Model has no embedded textures; external texture references may need review.'
        }
        else {
            $conversion.Status = 'exported'
            $conversion.Detail = 'PNG files written; unused-texture palette guesses still require visual review.'
        }
    }
    catch {
        $conversion.Status = 'failed'
        $conversion.Detail = $_.Exception.Message
        Write-Warning "$groupId : $($conversion.Detail)"
    }
    $conversions.Add($conversion)
    Write-CsvRow $conversionManifest $conversion
    if (($groupNumber % 100) -eq 0) {
        Write-Host "Converted $groupNumber texture groups."
    }
}

$pngTotal = 0
foreach ($conversion in $conversions) { $pngTotal += $conversion.PNGs }
$summary = [ordered]@{
    InputRoot = $inputRoot; OutputRoot = $outputRoot; RootFiles = $rootCount
    AreaCodes = @($AreaCodes)
    InspectedFiles = $records.Count
    ExtractedArchives = @($records | Where-Object Status -eq 'archive-extracted').Count
    DuplicateArchives = @($records | Where-Object Status -eq 'duplicate-archive').Count
    UnresolvedFiles = @($records | Where-Object Status -eq 'unresolved').Count
    FailedFiles = @($records | Where-Object Status -eq 'failed').Count
    ConversionGroups = $conversions.Count
    PNGs = $pngTotal
    GroupsNeedingReview = @($conversions | Where-Object Status -in @('needs-review', 'failed', 'no-textures')).Count
    Complete = $false
    Note = 'Supported Nitro texture pass only. Consult unresolved.csv, conversions.csv and logs; no full-game completeness claim.'
}
$summary | ConvertTo-Json | Set-Content -LiteralPath "$outputRoot\summary.json" -Encoding UTF8
$summary | Format-List
}
finally {
    foreach ($writer in $csvWriters.Values) { $writer.Dispose() }
    $runLock.Dispose()
}
