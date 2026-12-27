# Agent 4 automated regression tests for the 3ba3821f code-review findings.
# Includes the 998ed1d2 review regressions. They assert the FIXED behaviour, so on 3ba3821f the
# tests for the confirmed defects are expected to be RED. No private ROM and no real
# workspace are needed: tests build a tiny synthetic NDS image and a small inventory JSON
# under -TestRoot, and use the product helper types compiled by scripts/CompileAll2.ps1.
# Where a finding cannot be exercised without the real app, a real workspace or the real
# inventory, the test is a labelled source-contract test and the report says so.
# Run with Windows PowerShell 5.1 -STA:
#   powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File tests\agent4\Invoke-Agent4ReviewRegressionTests.ps1
[CmdletBinding()]
param(
    [string]$Root,
    [string]$TestRoot,
    [string[]]$Test
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if (!$Root) { $Root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path }
$Root = (Resolve-Path $Root).Path
if (!$TestRoot) { $TestRoot = Join-Path $env:TEMP ('dqix-agent4-review-tests-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName PresentationCore
Add-Type -AssemblyName PresentationFramework
Add-Type -AssemblyName WindowsBase
Add-Type -AssemblyName System.Web.Extensions

function Read-Source([string]$Relative) {
    return [IO.File]::ReadAllText((Join-Path $Root $Relative.Replace('/', '\')))
}
function Check([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw ('FAIL: ' + $Message) }
}
function Get-Sha256Bytes([byte[]]$Bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash($Bytes))).Replace('-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}
function Write-U32([byte[]]$Buffer, [int]$Offset, [long]$Value) {
    $u = [uint32]($Value -band 0xFFFFFFFF)
    $bytes = [BitConverter]::GetBytes($u)
    [Array]::Copy($bytes, 0, $Buffer, $Offset, 4)
}
function New-SyntheticRom([string]$Path, [byte[][]]$Files) {
    if ($Files.Count -lt 1) { throw 'A synthetic ROM needs at least one file.' }
    $fatOffset = 0x200
    $fatSize = 8 * $Files.Count
    $fntOffset = $fatOffset + $fatSize
    if (($fntOffset % 16) -ne 0) { $fntOffset += 16 - ($fntOffset % 16) }
    $fntSize = 0x20
    $dataStart = $fntOffset + $fntSize
    if (($dataStart % 0x200) -ne 0) { $dataStart += 0x200 - ($dataStart % 0x200) }
    $total = $dataStart
    foreach ($f in $Files) { $total += $f.Length }
    $bytes = New-Object 'byte[]' $total
    [Text.Encoding]::ASCII.GetBytes('DQIXTEST    ').CopyTo($bytes, 0)
    [Text.Encoding]::ASCII.GetBytes('YDQE').CopyTo($bytes, 12)
    [Text.Encoding]::ASCII.GetBytes('01').CopyTo($bytes, 16)
    Write-U32 $bytes 0x40 $fntOffset
    Write-U32 $bytes 0x44 $fntSize
    Write-U32 $bytes 0x48 $fatOffset
    Write-U32 $bytes 0x4C $fatSize
    Write-U32 $bytes ($fntOffset + 4) 0x00010000
    $cursor = $dataStart
    for ($i = 0; $i -lt $Files.Count; $i++) {
        Write-U32 $bytes ($fatOffset + 8 * $i) $cursor
        $end = $cursor + $Files[$i].Length
        Write-U32 $bytes ($fatOffset + 8 * $i + 4) $end
        [Array]::Copy($Files[$i], 0, $bytes, $cursor, $Files[$i].Length)
        $cursor = $end
    }
    [IO.File]::WriteAllBytes($Path, $bytes)
    return (Get-Sha256Bytes $bytes)
}
function New-InventoryFile([string]$Path, [string]$RomSha, [object[]]$Rows) {
    $sb = New-Object Text.StringBuilder
    [void]$sb.AppendLine('{')
    [void]$sb.AppendLine('  "SchemaVersion": 1,')
    [void]$sb.AppendLine('  "Kind": "dqix-universal-resource-inventory",')
    [void]$sb.AppendLine('  "RomSHA256": "' + $RomSha + '",')
    [void]$sb.AppendLine('  "Entries": [')
    for ($i = 0; $i -lt $Rows.Count; $i++) {
        $r = $Rows[$i]
        $line = '    {"ResourceId": "' + $r.ResourceId + '", "OriginalFilename": "' + $r.OriginalFilename + '", "OriginalPath": "' + $r.OriginalPath + '", "SourceContainer": "", "DetectedFormat": "' + $r.Format + '", "DetectionConfidence": "none", "ResourceCategory": "' + $r.Category + '", "ParentResourceId": "' + $r.Parent + '", "ExtractionAvailability": "on-demand", "ParsingStatus": "not-attempted", "IdentificationStatus": "identified", "Size": ' + $r.Size + ', "SHA256": "' + $r.Sha + '", "Signature": "", "ParseMessage": "", "DuplicateOf": "", "Depth": 0, "Layer": "", "Note": "", "Offset": 0, "CompressedSize": 0, "DecompressedSize": -1, "ChildCount": 0, "WorkspacePath": ""}'
        if ($i -lt $Rows.Count - 1) { $line += ',' }
        [void]$sb.AppendLine($line)
    }
    [void]$sb.AppendLine('  ]')
    [void]$sb.AppendLine('}')
    [IO.File]::WriteAllText($Path, $sb.ToString(), (New-Object Text.UTF8Encoding($false)))
}
function New-Row([string]$ResourceId, [string]$Name, [string]$OriginalPath, [string]$Category, [string]$Format, [long]$Size, [string]$Sha) {
    $row = New-Object 'Dqix.Working.DqixInventoryRow'
    $row.ResourceId = $ResourceId
    $row.OriginalFilename = $Name
    $row.OriginalPath = $OriginalPath
    $row.ResourceCategory = $Category
    $row.DetectedFormat = $Format
    $row.Size = $Size
    $row.SHA256 = $Sha
    return $row
}
function Get-PrivateField($Object, [string]$Name) {
    $type = $Object.GetType()
    while ($null -ne $type) {
        $field = $type.GetField($Name, [Reflection.BindingFlags]'Instance,NonPublic,Public')
        if ($null -ne $field) { return $field.GetValue($Object) }
        $type = $type.BaseType
    }
    throw ('No field ' + $Name + ' on ' + $Object.GetType().FullName)
}
function Get-ConvertedBatchResult($Page) {
    $prop = $Page.GetType().GetProperty('LastConvertedBatch', [Reflection.BindingFlags]'Instance,Public,NonPublic')
    if ($null -ne $prop) { return $prop.GetValue($Page, $null) }
    return (Get-PrivateField $Page 'lastConvertedBatch')
}
function New-HiddenHost($Page) {
    $form = New-Object System.Windows.Forms.Form
    $form.ShowInTaskbar = $false
    $form.FormBorderStyle = [System.Windows.Forms.FormBorderStyle]::None
    $form.StartPosition = [System.Windows.Forms.FormStartPosition]::Manual
    $form.Location = New-Object System.Drawing.Point(-4000, -4000)
    $form.Size = New-Object System.Drawing.Size(900, 700)
    $form.Opacity = 0.01
    $form.Controls.Add($Page)
    $form.Show()
    [System.Windows.Forms.Application]::DoEvents()
    return $form
}

# Small C# helper for the failure injection that needs its own thread.
Add-Type -TypeDefinition @'
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
public static class Agent4ReviewInjector
{
    // Deny rename on our own partial directory while the converter writes a large file.
    // Leave file creation and writes inside it alone. No handles on the chosen destination.
    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
    static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(
        string path, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);

    public sealed class MoveBlock : IDisposable
    {
        readonly ManualResetEvent release = new ManualResetEvent(false);
        readonly Thread watcher;
        public volatile bool Locked;
        public MoveBlock(string destination)
        {
            watcher = new Thread(delegate()
            {
                string parent = Path.GetDirectoryName(destination);
                string pattern = Path.GetFileName(destination) + ".dqix-partial-*";
                while (!release.WaitOne(1))
                {
                    foreach (string stage in Directory.GetDirectories(parent, pattern))
                    using (var handle = CreateFile(stage, 0x80000000, 3, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero))
                    {
                        if (handle.IsInvalid) continue;
                        Locked = true;
                        release.WaitOne();
                        return;
                    }
                }
            });
            watcher.IsBackground = true;
            watcher.Start();
        }
        public void Dispose() { release.Set(); watcher.Join(); release.Dispose(); }
    }

    public static Thread InjectEntryWhenFolderAppears(string folder, string entryName)
    {
        Thread thread = new Thread(delegate()
        {
            Stopwatch watch = Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < 20000 && !Directory.Exists(folder)) Thread.Sleep(1);
            if (Directory.Exists(folder))
            {
                try { Directory.CreateDirectory(Path.Combine(folder, entryName)); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        });
        thread.IsBackground = true;
        thread.Start();
        return thread;
    }
    public static Thread InjectChildDirectoryWhenExists(string folder, string entryName)
    {
        return InjectEntryWhenFolderAppears(folder, entryName);
    }
}
'@

$romDir = Join-Path $run 'roms'
[void][IO.Directory]::CreateDirectory($romDir)
$compileSw = [Diagnostics.Stopwatch]::StartNew()
if ($null -eq ('Dqix.Working.AllFilesPage' -as [type])) {
    if ([String]::IsNullOrWhiteSpace($env:DQIX_COMPILE_CACHE)) { $env:DQIX_COMPILE_CACHE = Join-Path $run 'compile-cache' }
    . (Join-Path $Root 'scripts\CompileAll2.ps1')
}
if ($null -eq ('Dqix.Working.AllFilesPage' -as [type])) { throw 'The reviewed helper types did not compile.' }
$compileMs = $compileSw.ElapsedMilliseconds

function Test-1_1 {
    # Metadata without a ROM source (behavioural) + explicit handoff contract (source-level).
    $data = New-Object 'byte[]' 64
    for ($i = 0; $i -lt 64; $i++) { $data[$i] = [byte]$i }
    $rom = Join-Path $romDir 't11-rom.nds'
    $sha = New-SyntheticRom $rom @(,$data)
    $inv = Join-Path $run 't11-inventory.json'
    New-InventoryFile $inv $sha @(@{ ResourceId = 'fat:0'; OriginalFilename = 'member.bin'; OriginalPath = 'data/member.bin'; Category = 'code'; Format = 'CODE'; Size = 64; Sha = (Get-Sha256Bytes $data); Parent = '' })
    $page = New-Object 'Dqix.Working.AllFilesPage'
    try {
        $page.SetInventoryPath($inv)
        Check ($page.LoadInventory($inv)) 'inventory loads without a ROM path'
        Check ($page.SelectRowById('fat:0')) 'row can be selected without a ROM source'
        Check ($page.DetailsText -match 'OriginalFilename' -and $page.DetailsText -match 'member\.bin') 'metadata is readable without a ROM source'
        $page.ShowBytes($page.CurrentRow, 0, 16)
        Check ($page.HexText -like 'Hex unavailable*') 'hex read refuses when no ROM source is bound'
    } finally { $page.Dispose() }

    $viewer = Read-Source 'src/DqixDesktop/DqixTextureViewer.cs'
    $builderMatch = [regex]::Match($viewer, 'AllFilesBrowser\.InventoryBuilder\s*=\s*delegate.*?\r?\n\s*\};', [Text.RegularExpressions.RegexOptions]::Singleline)
    Check $builderMatch.Success 'InventoryBuilder block found in DqixTextureViewer.cs'
    Check ($builderMatch.Value -notmatch 'Environment\.GetEnvironmentVariable') 'InventoryBuilder must not be the env-only ROM lookup (1.1)'
    $program = Read-Source 'src/DqixDesktop/Program.cs'
    $explicit = $false
    if ($program -match 'viewer\.\w*Rom\w*\s*\(') { $explicit = $true }
    $idx = 0
    while (-not $explicit) {
        $m = [regex]::Match($program, 'new\s+DqixTextureViewer\s*\(', [Text.RegularExpressions.RegexOptions]::RightToLeft)
        if ($idx -eq 0) { $matches = [regex]::Matches($program, 'new\s+DqixTextureViewer\s*\(') }
        $idx++
        if ($idx -gt $matches.Count) { break }
        $m = $matches[$idx - 1]
        $p = $m.Index + $m.Length
        $depth = 1; $commas = 0; $inString = $false; $quote = [char]0
        while ($p -lt $program.Length -and $depth -gt 0) {
            $c = $program[$p]
            if ($inString) {
                if ($c -eq '\') { $p += 2; continue }
                if ($c -eq $quote) { $inString = $false }
            } else {
                if ($c -eq '"' -or $c -eq "'") { $inString = $true; $quote = $c }
                elseif ($c -eq '(') { $depth++ }
                elseif ($c -eq ')') { $depth-- }
                elseif ($c -eq ',' -and $depth -eq 1) { $commas++ }
            }
            $p++
        }
        if ($commas -ge 2) { $explicit = $true }
    }
    Check $explicit 'Program passes the resolved ROM explicitly to DqixTextureViewer (constructor or method), not only through the environment (1.1)'
}

function Test-1_2 {
    $wanted = [DqixIndexRequirements]::For('ws-test', 'fingerprint-abc', 2)
    $dir = Join-Path $run 't12'
    [void][IO.Directory]::CreateDirectory($dir)
    $validRow = "M`tpkg.narc`tfile.bin`tunknown`t16`t"
    # A: header promises 1 member, cache has zero rows.
    $a = Join-Path $dir 'zero-rows.tsv'
    [IO.File]::WriteAllText($a, $wanted.Header(1, 0) + "`n", (New-Object Text.UTF8Encoding($false)))
    $ra = [DqixMemberIndex]::Load($a, $wanted)
    Check $ra.Refused ('zero-row cache that promises 1 member must be refused, got: ' + $ra.Detail)
    # B: header promises 2 members, only 1 row exists (truncated at a row boundary).
    $b = Join-Path $dir 'truncated-boundary.tsv'
    [IO.File]::WriteAllText($b, $wanted.Header(2, 0) + "`n" + $validRow + "`n", (New-Object Text.UTF8Encoding($false)))
    $rb = [DqixMemberIndex]::Load($b, $wanted)
    Check $rb.Refused ('cache truncated at a row boundary (header 2, rows 1) must be refused, got: ' + $rb.Detail)
    # C: header refusal count field 8 disagrees with R rows.
    $c = Join-Path $dir 'failure-count.tsv'
    [IO.File]::WriteAllText($c, $wanted.Header(1, 1) + "`n" + $validRow + "`n", (New-Object Text.UTF8Encoding($false)))
    $rc = [DqixMemberIndex]::Load($c, $wanted)
    Check $rc.Refused ('cache header failure count (field 8) mismatch must be refused, got: ' + $rc.Detail)
    # D: consistent cache is accepted.
    $d = Join-Path $dir 'good.tsv'
    [IO.File]::WriteAllText($d, $wanted.Header(1, 0) + "`n" + $validRow + "`n", (New-Object Text.UTF8Encoding($false)))
    $rd = [DqixMemberIndex]::Load($d, $wanted)
    Check ((-not $rd.Refused) -and $rd.FromCache -and $rd.Members.Count -eq 1) 'a consistent cache is still accepted'
}

function Test-1_3 {
    $a = New-Object 'byte[]' 64
    for ($i = 0; $i -lt 64; $i++) { $a[$i] = [byte]$i }
    $b = [byte[]]$a.Clone()
    $b[63] = [byte]($b[63] -bxor 1)
    $romA = Join-Path $romDir 't13-a.nds'; $romB = Join-Path $romDir 't13-b.nds'
    $memberSha = Get-Sha256Bytes $a
    $shaA = New-SyntheticRom $romA @(,$a)
    [void](New-SyntheticRom $romB @(,$b))
    $inv = Join-Path $run 't13-inventory.json'
    $rowSpec = @{ ResourceId = 'fat:0'; OriginalFilename = 'member.bin'; OriginalPath = 'data/member.bin'; Category = 'code'; Format = 'CODE'; Size = 64; Sha = $memberSha; Parent = '' }
    New-InventoryFile $inv $shaA @($rowSpec)
    $page = New-Object 'Dqix.Working.AllFilesPage'
    try {
        $page.SetInventoryPath($inv)
        Check ($page.LoadInventory($inv)) 'synthetic inventory loads'
        Check ($page.SelectRowById('fat:0')) 'row selected'
        $row = $page.CurrentRow
        # Wrong ROM, same resource id and length, one different byte.
        $page.SetRomPath($romB)
        $page.ShowBytes($row, 0, 16)
        Check ($page.HexText -like 'Hex unavailable*') ('partial hex read must refuse mismatched bytes, got: ' + $page.HexText)
        $page.ShowBytes($row, 0, 16)
        Check ($page.StatusText -match 'hash|sha|mismatch|differ' -or $page.HexText -match 'hash|sha|mismatch|differ') 'hex refusal names the hash/size mismatch'
        $destSingle = Join-Path $run 't13-single-bad'
        $res = $page.ExportConverted($row, $destSingle)
        Check ($res.Status -eq 'refused') ('single converted export with wrong ROM must refuse, got: ' + $res.Status + ' ' + $res.Message)
        Check ((-not (Test-Path -LiteralPath $destSingle)) -or (@(Get-ChildItem -LiteralPath $destSingle -Force).Count -eq 0)) 'refused single export leaves no destination files'
        $destBatch = Join-Path $run 't13-batch-bad'
        $bre = $page.ExportConvertedBatch(@($row), $destBatch)
        Check ($bre.Written -eq 0 -and $bre.Refused -eq 1) ('batch converted export with wrong ROM must refuse the row, got Written=' + $bre.Written + ' Refused=' + $bre.Refused)
        Check ((-not (Test-Path -LiteralPath $destBatch)) -or (@(Get-ChildItem -LiteralPath $destBatch -Force).Count -eq 0)) 'refused batch export leaves no destination files'
        # Raw extraction with wrong ROM: refused both before and after the fix.
        $destRaw = Join-Path $run 't13-raw-bad'
        [void][IO.Directory]::CreateDirectory($destRaw)
        $session = [DqixResourceAccess]::Open($romB)
        try {
            $raw = [Dqix.AllFilesPage]::ExtractSingle($session, $row, $run, $destRaw)
            Check ($raw.Written -eq 0 -and $raw.Failures.Count -eq 1) 'raw extraction refuses mismatched bytes'
        } finally { $session.Dispose() }
        # Matching ROM passes and provenance binds to the inventory row hash.
        $page.SetRomPath($romA)
        $page.ShowBytes($row, 0, 16)
        Check ($page.HexText -notlike 'Hex unavailable*') 'matching ROM hex read works'
        $destGood = Join-Path $run 't13-single-good'
        $good = $page.ExportConverted($row, $destGood)
        Check ($good.Status -eq 'pass') ('matching ROM single export passes, got: ' + $good.Message)
        Check ($good.SourceSHA256 -eq $memberSha) 'matching export source hash equals row SHA-256'
        $prov = Join-Path $destGood 'provenance.json'
        Check (Test-Path -LiteralPath $prov -PathType Leaf) 'provenance.json written on success'
        $provText = [IO.File]::ReadAllText($prov)
        Check (($provText | ConvertFrom-Json).SourceSHA256 -ceq $memberSha) 'provenance records the row SHA-256'
    } finally { $page.Dispose() }
}

function Test-MemberHash([bool]$Batch) {
    $label = if ($Batch) { 'batch' } else { 'single' }
    $dir = Join-Path $run ('member-' + $label)
    [void][IO.Directory]::CreateDirectory($dir)
    $bytes = [byte[]](0..63)
    $rom = Join-Path $romDir ('member-' + $label + '.nds')
    $romHash = New-SyntheticRom $rom @(,$bytes)
    $memberHash = Get-Sha256Bytes $bytes
    Check ($romHash -ne $memberHash) 'fixture needs distinct ROM and member digests'
    $spec = @{ ResourceId='fat:0'; OriginalFilename='member.bin'; OriginalPath='data/member.bin'; Category='code'; Format='CODE'; Size=$bytes.Length; Sha=$memberHash; Parent='' }
    $inv = Join-Path $dir 'inventory.json'
    foreach ($case in 'good','bad') {
        # Reopen the same inventory with just the member digest changed. No cached session.
        if ($case -eq 'bad') { $spec.Sha = $romHash }
        New-InventoryFile $inv $romHash @($spec)
        $page = New-Object 'Dqix.Working.AllFilesPage'
        try {
            Check ($page.LoadInventory($inv) -and $page.SelectRowById('fat:0')) 'member control inventory loads'
            $page.SetRomPath($rom)
            $row = $page.CurrentRow
            Check ($row.SHA256 -eq $spec.Sha -and $page.Inventory.RomSHA256 -eq $romHash) 'fixture hashes round-trip'
            $dest = Join-Path $dir $case
            if ($Batch) {
                $result = $page.ExportConvertedBatch(@($row), $dest)
                Check ($result.Rows.Count -eq 1 -and $result.Failed -eq 0) ('expected one processed row: ' + $result.Summary)
                $item = $result.Rows[0]
            } else { $item = $page.ExportConverted($row, $dest) }
            if ($case -eq 'good') {
                Check ($item.Status -eq 'pass' -and $item.SourceSHA256 -eq $memberHash) ('valid control must export: ' + $item.Message)
                if ($Batch) { Check ($result.Written -eq 1 -and $result.Refused -eq 0) 'valid batch control writes one row' }
                $proof = Get-Content -LiteralPath (Join-Path $item.Folder 'provenance.json') -Raw | ConvertFrom-Json
                Check ($proof.SourceSHA256 -ceq $memberHash) 'valid control records member SHA-256'
            } else {
                Check ($item.Status -eq 'refused') ("$label accepted a wrong member digest with the same ROM: status=" + $item.Status + ' recorded=' + $item.SourceSHA256)
                if ($Batch) { Check ($result.Written -eq 0 -and $result.Refused -eq 1) 'mismatched batch row must be refused' }
                Check ($item.Message -match 'hash|sha-?256|digest') ('refusal must identify the hash mismatch: ' + $item.Message)
                Check (!(Test-Path -LiteralPath $dest) -or @(Get-ChildItem -LiteralPath $dest -Force).Count -eq 0) 'refused conversion leaves no files'
            }
        } finally { $page.Dispose() }
    }
}
function Test-BSingle { Test-MemberHash $false }
function Test-BBatch { Test-MemberHash $true }

function Test-1_4 {
    # (a) Fail the move after one output is already in the destination.
    $big = [Text.Encoding]::ASCII.GetBytes(('0123456789abcdef' * 50000))  # 800,000 bytes -> ~4 MB C text
    $dest = Join-Path $run 't14-single'
    $injector = [Agent4ReviewInjector]::InjectEntryWhenFolderAppears($dest, 'provenance.json')
    $res = [DqixCovGapExports]::ExportConvertedRow('fat:0', 'data/member.bin', 'code', 'CODE', 'member.bin', $big, $null, $dest, [Threading.CancellationToken]::None)
    [void]$injector.Join(21000)
    $memberFile = Join-Path $dest 'member.c'
    $provFile = Join-Path $dest 'provenance.json'
    $errors14 = New-Object 'System.Collections.Generic.List[string]'
    $hasPartialOutput = (Test-Path -LiteralPath $memberFile -PathType Leaf)
    $hasProvenance = (Test-Path -LiteralPath $provFile -PathType Leaf)
    if ($hasPartialOutput -and -not $hasProvenance) { $errors14.Add('single export left output files without provenance after a failed second move: status=' + $res.Status + ' msg=' + $res.Message + ' destExists=' + (Test-Path -LiteralPath $dest -PathType Container) + ' member=' + $hasPartialOutput + ' prov=' + $hasProvenance + ' folder=' + $res.Folder) }
    if ($res.Status -eq 'pass') { $errors14.Add('single export with the second move blocked reported pass: ' + $res.Message) }
    $partials = @()
    if (Test-Path -LiteralPath $dest -PathType Container) { $partials = @(Get-ChildItem -LiteralPath $dest -Force -Directory | Where-Object { $_.Name -like '.dqix-partial-*' }) }
    if ($partials.Count -ne 0) { $errors14.Add('a .dqix-partial-* folder remains in the destination') }

    # (b) Async batch manifest failure must keep completed row counts and report the manifest error separately.
    $data = New-Object 'byte[]' 64
    for ($i = 0; $i -lt 64; $i++) { $data[$i] = [byte]$i }
    $rom = Join-Path $romDir 't14-rom.nds'
    $sha = New-SyntheticRom $rom @(,$data)
    $inv = Join-Path $run 't14-inventory.json'
    New-InventoryFile $inv $sha @(@{ ResourceId = 'fat:0'; OriginalFilename = 'member.bin'; OriginalPath = 'data/member.bin'; Category = 'code'; Format = 'CODE'; Size = 64; Sha = (Get-Sha256Bytes $data); Parent = '' })
    $page = New-Object 'Dqix.Working.AllFilesPage'
    $form = New-HiddenHost $page
    try {
        $page.SetInventoryPath($inv)
        Check ($page.LoadInventory($inv)) 'batch host inventory loads'
        $page.SetRomPath($rom)
        $row = New-Row 'fat:0' 'member.bin' 'data/member.bin' 'code' 'CODE' 64 (Get-Sha256Bytes $data)
        $batchRows = New-Object 'System.Collections.Generic.List[Dqix.Working.DqixInventoryRow]'
        $batchRows.Add($row)
        $batchDest = Join-Path $run 't14-batch-manifest'
        $inj = [Agent4ReviewInjector]::InjectEntryWhenFolderAppears($batchDest, 'converted-export-manifest.txt')
        Check ($page.StartExportConvertedBatch($batchRows, $batchDest)) 'async batch starts'
        Check ($page.WaitForConvertedBatch(30000)) 'async batch finishes'
        [void]$inj.Join(21000)
        $batch = Get-ConvertedBatchResult $page
        if ($null -eq $batch) { $errors14.Add('async batch does not publish its result record when the manifest write fails') }
        else {
            if ($batch.Written -ne 1) { $errors14.Add('completed row count is lost when the manifest fails, got Written=' + $batch.Written) }
            if ($batch.Rows.Count -ne 1) { $errors14.Add('row result is lost when the manifest fails, got rows=' + $batch.Rows.Count) }
            if ($batch.Failed -lt 1 -or $batch.Failures.Count -lt 1) { $errors14.Add('manifest failure is not reported as a failure') }
        }
        if (@(Get-ChildItem -LiteralPath $batchDest -Recurse -Filter '*.c' -File -ErrorAction SilentlyContinue).Count -ne 1) { $errors14.Add('passed row output is not on disk after the manifest failure') }
    } finally {
        try { $form.Close() } catch { }
        try { $form.Dispose() } catch { }
        try { $page.Dispose() } catch { }
    }
    if ($errors14.Count -gt 0) { throw ('FAIL: ' + ($errors14.ToArray() -join ' || ')) }
}

function Test-2_1 {
    # OBJ writer: a part with no UVs followed by a part with UVs.
    $writeObj = [DqixMapGeometryExport].GetMethod('WriteObj', [Reflection.BindingFlags]'Static,NonPublic')
    Check ($null -ne $writeObj) 'WriteObj found'
    function New-Part([string]$Name, [double[]]$Coords, [double[]]$UvCoords) {
        $p = New-Object 'DqixModelPart'
        $p.ModelName = $Name
        $p.MaterialName = 'mat'
        for ($i = 0; $i -lt $Coords.Length; $i += 3) { $p.Positions.Add((New-Object 'System.Windows.Media.Media3D.Point3D' $Coords[$i], $Coords[$i + 1], $Coords[$i + 2])) }
        if ($null -ne $UvCoords) {
            for ($i = 0; $i -lt $UvCoords.Length; $i += 2) { $p.UV.Add((New-Object 'System.Windows.Point' $UvCoords[$i], $UvCoords[$i + 1])) }
        }
        $p.Indices.Add(0); $p.Indices.Add(1); $p.Indices.Add(2)
        return $p
    }
    function Invoke-ObjCase([string]$OutPath, $Parts) {
        $list = New-Object 'System.Collections.Generic.List[DqixModelPart]'
        foreach ($p in $Parts) { $list.Add($p) }
        $args = @($OutPath, $list.PSObject.BaseObject, [Threading.CancellationToken]::None, $false, '', $null, 0, 0, 0, [double]0, [double]0, [double]0, [double]0, [double]0, [double]0)
        [void]$writeObj.Invoke($null, $args)
        return [IO.File]::ReadAllLines($OutPath)
    }
    $none = New-Part 'A' @(0, 0, 0, 1, 0, 0, 0, 1, 0) $null
    $uv = New-Part 'B' @(0, 0, 0, 0, 1, 0, 1, 0, 0) @(0.25, 0.5, 0.5, 0.75, 0.75, 0.25)
    $lines = Invoke-ObjCase (Join-Path $run 't21-a-then-b.obj') @($none, $uv)
    $faces = @($lines | Where-Object { $_ -like 'f *' })
    $vtCount = @($lines | Where-Object { $_ -like 'vt *' }).Count
    Check ($faces.Count -eq 2) ('two faces written, got ' + $faces.Count)
    Check ($vtCount -eq 3) ('three vt lines written, got ' + $vtCount)
    Check ($faces[0] -eq 'f 1 2 3') ('untextured face is f 1 2 3, got: ' + $faces[0])
    Check ($faces[1] -eq 'f 4/1 5/2 6/3') ('textured face must reference its own UVs 1..3, got: ' + $faces[1])
    $lines2 = Invoke-ObjCase (Join-Path $run 't21-b-then-a.obj') @($uv, $none)
    $faces2 = @($lines2 | Where-Object { $_ -like 'f *' })
    Check ($faces2[0] -eq 'f 1/1 2/2 3/3' -and $faces2[1] -eq 'f 4 5 6') ('reverse order keeps indexes separate, got: ' + ($faces2 -join ' | '))

    # OBJ material key must include opacity when two parts share model/material name and colour.
    $writeMtl = [DqixMapGeometryExport].GetMethod('WriteObjMaterials', [Reflection.BindingFlags]'Static,NonPublic')
    Check ($null -ne $writeMtl) 'WriteObjMaterials found'
    $p1 = New-Part 'M' @(0, 0, 0, 1, 0, 0, 0, 1, 0) $null
    $p2 = New-Part 'M' @(0, 0, 0, 1, 0, 0, 0, 1, 0) $null
    foreach ($p in @($p1, $p2)) { $p.ModelName = 'model'; $p.MaterialName = 'same'; $p.HasFlatColor = $true; $p.FlatR = 200; $p.FlatG = 100; $p.FlatB = 50; $p.DoubleSided = false }
    $p1.NativeAlpha = 31; $p1.HasAlpha = $false
    $p2.NativeAlpha = 15; $p2.HasAlpha = $true
    $plist = New-Object 'System.Collections.Generic.List[DqixModelPart]'
    $plist.Add($p1); $plist.Add($p2)
    $scene = New-Object 'DqixAreaScenes+Scene'
    $mtlDir = Join-Path $run 't21-mtl'; [void][IO.Directory]::CreateDirectory($mtlDir)
    # Build an explicit object[] with BaseObject values: a PowerShell array literal wraps
    # values in PSObject and MethodInfo.Invoke then fails to convert them.
    $margs = New-Object 'object[]' 7
    $margs[0] = [string]$mtlDir
    $margs[1] = [string]'T21'
    $margs[2] = $scene.PSObject.BaseObject
    $margs[3] = $plist.PSObject.BaseObject
    $margs[4] = [Threading.CancellationToken]::None
    $margs[5] = [string]''
    $margs[6] = [int]0
    [void]$writeMtl.Invoke($null, $margs)
    $mtlText = [IO.File]::ReadAllText([string]$margs[5])
    $mtlCount = ([regex]::Matches($mtlText, '(?m)^newmtl\s')).Count
    Check ($mtlCount -eq 2) ('two opaque/translucent materials with the same name need two MTL definitions, got ' + $mtlCount)
    Check ($mtlText -match '(?m)^d\s') 'translucent material keeps its d opacity line in the MTL'
}

function Test-2_2 {
    $swType = [DqixMapGeometryExport].GetNestedType('SceneWriter', [Reflection.BindingFlags]'Public,NonPublic')
    Check ($null -ne $swType) 'SceneWriter nested type found'
    $ctor = $swType.GetConstructors([Reflection.BindingFlags]'Instance,Public,NonPublic')[0]
    $scene = New-Object 'DqixAreaScenes+Scene'
    $result = New-Object 'DqixMapGeometryExport+Result'
    $parts = New-Object 'System.Collections.Generic.List[DqixModelPart]'
    $wdir = Join-Path $run 't22'; [void][IO.Directory]::CreateDirectory($wdir)
    $ctorArgs = New-Object 'object[]' 7
    $ctorArgs[0] = $scene.PSObject.BaseObject
    $ctorArgs[1] = [string]'T22'
    $ctorArgs[2] = [string]$wdir
    $ctorArgs[3] = $false
    $ctorArgs[4] = [Threading.CancellationToken]::None
    $ctorArgs[5] = $result.PSObject.BaseObject
    $ctorArgs[6] = $parts.PSObject.BaseObject
    $writer = $ctor.Invoke($ctorArgs)
    $rawWriter = $writer.PSObject.BaseObject
    $materialsField = $swType.GetField('materials', [Reflection.BindingFlags]'Instance,NonPublic')
    $texturesField = $swType.GetField('textures', [Reflection.BindingFlags]'Instance,NonPublic')
    $samplersField = $swType.GetField('samplers', [Reflection.BindingFlags]'Instance,NonPublic')
    $build = $swType.GetMethod('BuildMaterial', [Reflection.BindingFlags]'Instance,NonPublic')
    $pngPath = Join-Path $wdir 'tex.png'
    $bmp = New-Object System.Drawing.Bitmap 2, 2
    try {
        $bmp.SetPixel(0, 0, [System.Drawing.Color]::FromArgb(255, 0, 0, 0))
        $bmp.SetPixel(1, 0, [System.Drawing.Color]::FromArgb(0, 0, 0, 255))
        $bmp.SetPixel(0, 1, [System.Drawing.Color]::FromArgb(255, 255, 255, 255))
        $bmp.SetPixel(1, 1, [System.Drawing.Color]::FromArgb(255, 255, 0, 0))
        $bmp.Save($pngPath, [System.Drawing.Imaging.ImageFormat]::Png)
    } finally { $bmp.Dispose() }
    function Get-Wrap([uint32]$Parameters) {
        $part = New-Object 'DqixModelPart'
        $part.ModelName = 'm'; $part.MaterialName = 'mat'; $part.HasFlatColor = $false; $part.NativeAlpha = 31; $part.HasAlpha = $false; $part.DoubleSided = $false
        $part.TexturePath = $pngPath
        $state = New-Object 'DqixAreaScenes+PartState'
        $state.Part = $part
        $state.Rest = New-Object 'DqixAreaScenes+MaterialFrame'
        $addr = New-Object 'DqixModelResources+Addressing'
        $addr.Parameters = $Parameters
        $state.Address = $addr
        $rawState = $state.PSObject.BaseObject
        $invokeArgs = New-Object 'object[]' 1
        $invokeArgs[0] = $rawState
        $mi = [int]$build.Invoke($rawWriter, $invokeArgs)
        $mats = $materialsField.GetValue($rawWriter)
        $mat = ($mats[$mi] | ConvertFrom-Json)
        $texs = $texturesField.GetValue($rawWriter)
        $tex = ($texs[[int]$mat.pbrMetallicRoughness.baseColorTexture.index] | ConvertFrom-Json)
        $samps = $samplersField.GetValue($rawWriter)
        $samp = ($samps[[int]$tex.sampler] | ConvertFrom-Json)
        return @([int]$samp.wrapS, [int]$samp.wrapT)
    }
    # S axis: repeat off/mirror off -> clamp; off/on -> clamp (mirror without repeat is clamp);
    # repeat on/mirror off -> repeat; repeat on/mirror on -> mirrored repeat.
    $casesS = @(
        @{ Name = 'S off/off'; Params = [uint32]0; Want = 33071 },
        @{ Name = 'S off/mirror'; Params = [uint32]0x40000; Want = 33071 },
        @{ Name = 'S repeat/off'; Params = [uint32]0x10000; Want = 10497 },
        @{ Name = 'S repeat/mirror'; Params = [uint32]0x50000; Want = 33648 }
    )
    foreach ($c in $casesS) {
        $w = Get-Wrap $c.Params
        Check ($w[0] -eq $c.Want) ($c.Name + ' wrapS expected ' + $c.Want + ', got ' + $w[0])
        Check ($w[1] -eq 33071) ($c.Name + ' wrapT must stay clamp 33071, got ' + $w[1])
    }
    $casesT = @(
        @{ Name = 'T off/off'; Params = [uint32]0; Want = 33071 },
        @{ Name = 'T off/mirror'; Params = [uint32]0x80000; Want = 33071 },
        @{ Name = 'T repeat/off'; Params = [uint32]0x20000; Want = 10497 },
        @{ Name = 'T repeat/mirror'; Params = [uint32]0xA0000; Want = 33648 }
    )
    foreach ($c in $casesT) {
        $w = Get-Wrap $c.Params
        Check ($w[1] -eq $c.Want) ($c.Name + ' wrapT expected ' + $c.Want + ', got ' + $w[1])
        Check ($w[0] -eq 33071) ($c.Name + ' wrapS must stay clamp 33071, got ' + $w[0])
    }
}

function Test-2_3 {
    # Source-contract part: the panel must pass SelectedTimeOfDay and the success line must name the phase.
    # A mixed day-only/night-only scene render in Blender still needs a real map and is not automated here.
    $areas = Read-Source 'src/DqixDesktop/Maps/DqixAreaScenes.cs'
    $geo = [regex]::Match($areas, 'public DqixMapGeometryExport\.Result ExportGeometryTo\(string folder\)(.*?)(?=static string SuccessLine)', [Text.RegularExpressions.RegexOptions]::Singleline)
    Check $geo.Success 'ExportGeometryTo method found'
    Check ($geo.Value -match 'SelectedTimeOfDay') 'ExportGeometryTo passes the panel SelectedTimeOfDay to GeometryAction (2.3)'
    $sc = [regex]::Match($areas, 'public DqixMapGeometryExport\.Result ExportSceneTo\(string folder\)(.*?)(?=protected override void Dispose)', [Text.RegularExpressions.RegexOptions]::Singleline)
    Check $sc.Success 'ExportSceneTo method found'
    Check ($sc.Value -match 'SelectedTimeOfDay') 'ExportSceneTo passes the panel SelectedTimeOfDay to SceneAction (2.3)'
    $success = [regex]::Match($areas, 'static string SuccessLine\(DqixMapGeometryExport\.Result written\)(.*?)(?=public DqixMapGeometryExport\.Result ExportSceneTo)', [Text.RegularExpressions.RegexOptions]::Singleline)
    $sceneSuccess = [regex]::Match($areas, 'static string SceneSuccessLine\(DqixMapGeometryExport\.Result written\)(.*?)(?=public DqixMapGeometryExport\.Result ExportSceneTo)', [Text.RegularExpressions.RegexOptions]::Singleline)
    Check ($success.Success -and $sceneSuccess.Success) 'success-line methods found'
    Check (($success.Value + $sceneSuccess.Value) -match '(?i)day phase|phase\s*["'']?\s*\+|TimeOfDay') 'export success lines name the exported day phase (2.3)'
}

function Test-3_1 {
    # Source-contract test for the transaction/journal defect (needs the real preparation kernel to fault-inject a lock).
    $prepare = Read-Source 'src/DqixDesktop/Preparation/PrepareService.cs'
    Check ($prepare -notmatch 'finally\s*\{\s*transaction\.Abort\(\)\s*;\s*\}') 'PrepareService must not close the journal in finally before rollback succeeds (3.1)'
    $tx = Read-Source 'src/DqixDesktop/Preparation/PreparationTransaction.cs'
    $abort = [regex]::Match($tx, 'public\s+void\s+Abort\s*\(\s*\)\s*\{([^}]*)\}', [Text.RegularExpressions.RegexOptions]::Singleline)
    if ($abort.Success) {
        Check ($abort.Groups[1].Value -notmatch 'File\.Delete\(JournalPath\)') 'Abort() must not delete the journal unconditionally before rollback is confirmed (3.1)'
    }
    $receipt = [regex]::Match($tx, 'static string ReceiptProblem\(string build, string receiptPath, CancellationToken token\)(.*?)(?=static void DeleteFolder)', [Text.RegularExpressions.RegexOptions]::Singleline)
    Check $receipt.Success 'ReceiptProblem found'
    Check ($receipt.Value -match 'OperationCanceledException') 'ReceiptProblem rethrows OperationCanceledException instead of swallowing it (3.1)'
}

function Test-3_2 {
    # Source-contract test for sibling grouping in AllFilesPage and the preview probe; the perf
    # measurement needs the real 104,031-row inventory.
    $pageSrc = Read-Source 'src/DqixDesktop/Shell/AllFilesPage.cs'
    $sib = [regex]::Match($pageSrc, 'ReadSiblingSources\(DqixResourceSession session, DqixInventoryRow row\)(.*?)(?=public DqixTextureMemberPreview ReadTextureMember)', [Text.RegularExpressions.RegexOptions]::Singleline)
    Check $sib.Success 'ReadSiblingSources method found in AllFilesPage.cs'
    Check ($sib.Value -notmatch 'foreach\s*\([^)]*inventory\.Entries') 'ReadSiblingSources must not scan every inventory entry on each call (3.2)'
    Check ($sib.Value -match 'TryGetValue|siblingIndex|SiblingIndex|siblingsByParent') 'ReadSiblingSources uses an index per loaded inventory instead of a full scan (3.2)'
    $probe = Read-Source 'tests/coverage/DqixPreviewCompletionProbe.cs'
    $block = [regex]::Match($probe, 'foreach \(DqixInventoryRow sibling in siblingsByParent\[parent\]\)(.*?)siblingCache\[parent\] = siblings;', [Text.RegularExpressions.RegexOptions]::Singleline)
    Check $block.Success 'sibling loop found in probe'
    Check ($block.Value -notmatch 'catch\s*\{\s*\}') 'sibling loop must not swallow every read error (3.2)'
    Check ($block.Value -match 'sibling\.ResourceId|ReferenceEquals\(sibling|sibling\s*==\s*target\.Entry|sibling\s*!=\s*target\.Entry') 'sibling loop excludes the current row (3.2)'
    Check ($block.Value -match 'ThrowIfCancellationRequested|IsCancellationRequested') 'sibling loop honours cancellation (3.2)'
    Check ($probe -match 'MaxSiblingCache|SiblingCacheLimit|siblingCache\.Count\s*[<>]') 'sibling byte cache is bounded (3.2)'
}

function Test-3_3 {
    $e33 = New-Object 'System.Collections.Generic.List[string]'
    function Add33([bool]$Condition, [string]$Message) { if (-not $Condition) { $e33.Add($Message) } }
    $entry = New-Object 'byte[]' 64
    for ($i = 0; $i -lt 64; $i++) { $entry[$i] = [byte]$i }
    $rom = Join-Path $romDir 't33-rom.nds'
    $sha = New-SyntheticRom $rom @(,$entry)
    $inv = Join-Path $run 't33-inventory.json'
    New-InventoryFile $inv $sha @(@{ ResourceId = 'fat:0'; OriginalFilename = 'member.bin'; OriginalPath = 'data/member.bin'; Category = 'code'; Format = 'CODE'; Size = 64; Sha = (Get-Sha256Bytes $entry); Parent = '' })
    $entrySha = Get-Sha256Bytes $entry
    $rows501 = New-Object 'System.Collections.Generic.List[Dqix.Working.DqixInventoryRow]'
    for ($i = 0; $i -lt 501; $i++) { $rows501.Add((New-Row 'fat:0' ('m' + $i + '.bin') ('data/m' + $i + '.bin') 'code' 'CODE' 64 $entrySha)) }
    $page = New-Object 'Dqix.Working.AllFilesPage'
    $form = New-HiddenHost $page
    try {
        $page.SetInventoryPath($inv)
        Add33 ($page.LoadInventory($inv)) 'inventory loads'
        $page.SetRomPath($rom)
        # Raw batch refuses 501 rows.
        $session = [DqixResourceAccess]::Open($rom)
        try {
            $rawDest = Join-Path $run 't33-raw-501'
            $threw = $false
            try { [void][Dqix.Working.DqixAllFilesStore]::ExtractBatch($session, $rows501, $run, $rawDest, 500, [Threading.CancellationToken]::None, $null) }
            catch { $threw = $true; Add33 ($_.Exception.Message -match 'exceeds the limit of 500') ('raw batch 501 message: ' + $_.Exception.Message) }
            Add33 $threw 'raw ExtractBatch refuses 501 rows'
            Add33 ((-not (Test-Path -LiteralPath $rawDest)) -or (@(Get-ChildItem -LiteralPath $rawDest -Force).Count -eq 0)) 'raw 501 refusal writes nothing'
        } finally { $session.Dispose() }
        # Converted sync batch refuses 501 rows.
        $syncDest = Join-Path $run 't33-sync-501'
        $sync = $page.ExportConvertedBatch($rows501, $syncDest)
        Add33 ($sync.Written -eq 0 -and $sync.Failures.Count -eq 1 -and ($sync.Failures[0] -match 'exceeds the limit of 500')) 'sync ExportConvertedBatch refuses 501 rows'
        Add33 ((-not (Test-Path -LiteralPath $syncDest)) -or (@(Get-ChildItem -LiteralPath $syncDest -Force).Count -eq 0)) 'sync converted 501 refusal writes nothing'
        # Converted async batch refuses 501 rows before starting.
        $asyncDest = Join-Path $run 't33-async-501'
        $started = $page.StartExportConvertedBatch($rows501, $asyncDest)
        if ($started) {
            # Let the worker finish or cancel so the test leaves no running worker.
            [void]$page.WaitForConvertedBatch(500)
            try { $page.CancelExtractBatch() } catch { }
            $ev = Get-PrivateField $page 'convertDone'
            $w = [Diagnostics.Stopwatch]::StartNew()
            while (-not $ev.IsSet -and $w.ElapsedMilliseconds -lt 15000) { [System.Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 10 }
        }
        Add33 (-not $started) 'async StartExportConvertedBatch refuses 501 rows like the sync overload (3.3)'
        Add33 ((-not (Test-Path -LiteralPath $asyncDest)) -or (@(Get-ChildItem -LiteralPath $asyncDest -Force).Count -eq 0)) 'async 501 refusal writes nothing'
    } finally {
        try { $form.Close() } catch { }
        try { $form.Dispose() } catch { }
        try { $page.Dispose() } catch { }
    }

    # Disposal during a running converted batch cancels the token and preserves the completed-row record.
    $files = New-Object 'System.Collections.Generic.List[byte[]]'
    $rowSpecs = New-Object 'System.Collections.Generic.List[object]'
    for ($i = 0; $i -lt 18; $i++) {
        $b = New-Object 'byte[]' 150000
        for ($j = 0; $j -lt $b.Length; $j++) { $b[$j] = [byte](($j + $i) -band 0xFF) }
        $files.Add($b)
        $rowSpecs.Add(@{ ResourceId = ('fat:' + $i); OriginalFilename = ('big' + $i + '.bin'); OriginalPath = ('data/big' + $i + '.bin'); Category = 'code'; Format = 'CODE'; Size = $b.Length; Sha = (Get-Sha256Bytes $b); Parent = '' })
    }
    $rom2 = Join-Path $romDir 't33-slow-rom.nds'
    $sha2 = New-SyntheticRom $rom2 $files.ToArray()
    $inv2 = Join-Path $run 't33-slow-inventory.json'
    New-InventoryFile $inv2 $sha2 $rowSpecs.ToArray()
    $page2 = New-Object 'Dqix.Working.AllFilesPage'
    $form2 = New-HiddenHost $page2
    $page2.SetInventoryPath($inv2)
    Add33 ($page2.LoadInventory($inv2)) 'slow batch inventory loads'
    $page2.SetRomPath($rom2)
    $rowList = New-Object 'System.Collections.Generic.List[Dqix.Working.DqixInventoryRow]'
    for ($i = 0; $i -lt 18; $i++) {
        $r = $rowSpecs[$i]
        $rowList.Add((New-Row $r.ResourceId $r.OriginalFilename $r.OriginalPath 'code' 'CODE' $r.Size $r.Sha))
    }
    $slowDest = Join-Path $run 't33-dispose'
    Add33 ($page2.StartExportConvertedBatch($rowList, $slowDest)) 'slow async batch starts'
    $wait = [Diagnostics.Stopwatch]::StartNew()
    while (-not (Test-Path -LiteralPath $slowDest -PathType Container) -and $wait.ElapsedMilliseconds -lt 5000) { [System.Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 1 }
    Start-Sleep -Milliseconds 25
    $page2.Dispose()
    try { $form2.Close() } catch { }
    try { $form2.Dispose() } catch { }
    $ev2 = Get-PrivateField $page2 'convertDone'
    $w2 = [Diagnostics.Stopwatch]::StartNew()
    while (-not $ev2.IsSet -and $w2.ElapsedMilliseconds -lt 60000) { [System.Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 10 }
    Add33 $ev2.IsSet 'worker signals completion after the page is disposed'
    $batch2 = Get-ConvertedBatchResult $page2
    Add33 ($null -ne $batch2) 'disposed page keeps the completed-row record from the worker (3.3)'
    if ($null -ne $batch2) {
        Add33 ($batch2.Cancelled) ('disposal cancels the running converted batch, got Cancelled=' + $batch2.Cancelled + ' Written=' + $batch2.Written)
        Add33 ($batch2.Rows.Count -lt 18 -and $batch2.Written -lt 18) ('disposal stops the batch before all rows, got rows=' + $batch2.Rows.Count + ' written=' + $batch2.Written)
    }
    if ($e33.Count -gt 0) { throw ('FAIL: ' + ($e33.ToArray() -join ' || ')) }
}

function Test-4_1 {
    # Renderer flag on a zero-area (degenerate) triangle and a visible flat triangle.
    function Render-Part($Part) {
        $parts = New-Object 'System.Collections.Generic.List[DqixModelPart]'
        $parts.Add($Part)
        $center = New-Object 'System.Windows.Media.Media3D.Point3D' 0, 0, 0
        $radius = [double]0
        $fitArgs = @($parts, $center, $radius)
        [void][DqixModelCameraBounds]::Fit($parts, [ref]$center, [ref]$radius)
        $camera = New-Object 'DqixModelCamera'
        $camera.Center = $center; $camera.Radius = $radius; $camera.Distance = $radius * 2.8; $camera.Yaw = 0.6; $camera.Pitch = 0.2
        $options = New-Object 'DqixModelRasterOptions'
        $options.DrawTextured = $false; $options.TwoSided = $true; $options.HonorDoubleSided = $true
        $options.Sampling = [DqixModelSampling]::Nearest; $options.Supersample = 1
        $options.BackgroundR = 28; $options.BackgroundG = 32; $options.BackgroundB = 42
        $frame = New-Object 'DqixModelFrame' 96, 96, 28, 32, 42
        [void][DqixModelRasterizer]::Render($frame, $camera, $parts, $null, $options, [Threading.CancellationToken]::None)
        return $frame
    }
    function New-FlatPart([double[]]$Coords) {
        $p = New-Object 'DqixModelPart'
        $p.ModelName = 'm'; $p.MaterialName = 'mat'; $p.HasFlatColor = $true; $p.NativeAlpha = 31; $p.DoubleSided = $true
        $p.FlatR = 200; $p.FlatG = 120; $p.FlatB = 80
        for ($i = 0; $i -lt $Coords.Length; $i += 3) { $p.Positions.Add((New-Object 'System.Windows.Media.Media3D.Point3D' $Coords[$i], $Coords[$i + 1], $Coords[$i + 2])) }
        $p.Indices.Add(0); $p.Indices.Add(1); $p.Indices.Add(2)
        return $p
    }
    $degenerate = Render-Part (New-FlatPart @(0, 0, 0, 1, 0, 0, 2, 0, 0))
    Check ($degenerate.Width -gt 0 -and $degenerate.Height -gt 0) 'degenerate render still produces a frame with dimensions'
    Check (-not $degenerate.HasVisibleGeometry) 'degenerate triangle must not report visible geometry'
    $visible = Render-Part (New-FlatPart @(0, 0, 0, 1, 0, 0, 0, 1, 0))
    Check ($visible.HasVisibleGeometry) 'a flat-coloured visible triangle reports HasVisibleGeometry=true'
    $probe = Read-Source 'tests/coverage/DqixPreviewCompletionProbe.cs'
    Check ($probe -match 'HasVisibleGeometry') 'preview probe checks HasVisibleGeometry before marking a model preview as pass (4.1)'
}

function Test-4_2 {
    # Source-contract test for the verifier direction; the full ledger run needs the real ledger and manifests.
    $verify = Read-Source 'tests/coverage/Verify-DqixCoverageLedger.ps1'
    $all = [regex]::Match($verify, '\$BaselineMinYesAll\s*=\s*@\{(.*?)\}', [Text.RegularExpressions.RegexOptions]::Singleline)
    $ng = [regex]::Match($verify, '\$BaselineMinYesNonGap\s*=\s*@\{(.*?)\}', [Text.RegularExpressions.RegexOptions]::Singleline)
    Check ($all.Success -and $ng.Success) 'baseline minimum tables found'
    Check ($all.Groups[1].Value -notmatch '(?m)^\s*failure\s*=') 'failure must not have a monotonic all-row baseline floor (4.2)'
    Check ($ng.Groups[1].Value -notmatch '(?m)^\s*failure\s*=') 'failure must not have a monotonic non-gap baseline floor (4.2)'
    Check ($verify -match 'failure=yes but failure_reason is empty') 'unresolved failure rows still require a reason (4.2)'
}

function Test-EquipmentStage {
    # Exercise real staging and materialization, bypassing just the folder picker.
    $runtime = Join-Path $run 'runtime'
    $build = Join-Path $runtime 'rom-scope\build'
    [void][IO.Directory]::CreateDirectory($build)
    $bytes = [byte[]](0..63)
    $rom = Join-Path $romDir 'stage.nds'
    [void](New-SyntheticRom $rom @(,$bytes))
    $row = New-Row 'fat:0' 'member.bin' 'data/member.bin' 'code' 'CODE' $bytes.Length (Get-Sha256Bytes $bytes)
    $layout = [Dqix.Working.DqixRuntimeLayout]
    $prior = $layout::Workspace
    $page = New-Object 'Dqix.Working.AllFilesPage'
    try {
        $layout::Configure($runtime)
        $library = [DqixViewerLibrary]::new([Dqix.Data.DqixRow[]]@(), [Dqix.Data.DqixRow[]]@(), $build, [string[]]@())
        $library.ModelOptions = New-Object DqixModelOptions
        $library.ModelOptions.Workspace = $build
        if ([DqixTextureViewer].GetMethod('ExportEquipmentSetTo')) {
            $inventoryPath = Join-Path $run 'equipment-inventory.json'
            $spec = @{ ResourceId='fat:0'; OriginalFilename='member.bin'; OriginalPath='data/member.bin'; Category='code'; Format='CODE'; Size=$bytes.Length; Sha=$row.SHA256; Parent='' }
            New-InventoryFile $inventoryPath (Get-Sha256Bytes ([IO.File]::ReadAllBytes($rom))) @($spec)
            $viewer = [DqixTextureViewer]::new($library, (Join-Path $run 'equipment-selections'))
            try {
                $viewer.SuppressErrorDialogs = $true
                $viewer.AllFilesBrowser.SetRomPath($rom)
                $viewer.AllFilesBrowser.SetInventoryPath($inventoryPath)
                Check ($viewer.AllFilesBrowser.LoadInventory($inventoryPath)) 'synthetic inventory loads'
                $entry = New-Object 'Dqix.Working.DqixEquipmentItemExportEntry'
                $entry.ResourceId = 'fat:0'; $entry.Kind = 'model'; $entry.EntityId = 'equipment:1'
                $destination = Join-Path $run 'equipment-output'
                [void][IO.Directory]::CreateDirectory($destination)
                $result = $viewer.ExportEquipmentSetTo([Dqix.Working.DqixEquipmentItemExportEntry[]]@($entry), $destination)
                Check ($result -match 'exported 1 related resource') $result
                $file = Join-Path $destination 'model_member.bin'
                Check ((Get-Sha256Bytes ([IO.File]::ReadAllBytes($file))) -eq $row.SHA256) 'export preserves member bytes'
                Check ((Get-Content (Join-Path $destination 'manifest.sha256') -Raw).Trim() -ceq ($row.SHA256 + '  model_member.bin')) 'manifest binds the member hash'
            } finally { $viewer.Dispose() }
            return
        }
        $stage = [DqixTextureViewer].GetMethod('StageExternalMember', [Reflection.BindingFlags]'Static,NonPublic').Invoke($null, @($library))
        $page.SetWorkspace($build)
        $page.SetRomPath($rom)
        $source = $page.MaterializeRow($row, $stage)
        Check ((Get-Sha256Bytes ([IO.File]::ReadAllBytes($source))) -eq $row.SHA256) 'stage contains the member'
        $viewer = Read-Source 'src/DqixDesktop/DqixTextureViewer.cs'
        $body = [regex]::Match($viewer, '(?s)string ExportEquipmentSet\(.*?\n    \}').Value
        $call = [regex]::Match($body, 'DqixAllFiles\.ExportRaw\(source,\s*(\w+),')
        Check $call.Success 'guarded export call changed; review adapter against the new handler'
        $roots = @{ workspace=$build; directory=$stage }
        $rootArg = $roots[$call.Groups[1].Value]
        Check (![string]::IsNullOrEmpty($rootArg)) 'unknown source root in equipment export'
        $hash = [DqixAllFiles]::ExportRaw($source, $rootArg, (Join-Path $run 'equipment-member.bin'))
        Check ($hash -eq $row.SHA256) 'equipment export preserves the staged member'
    } finally {
        $page.Dispose()
        $layout.GetField('workspace', [Reflection.BindingFlags]'Static,NonPublic').SetValue($null, $prior)
    }
}

function Test-SemanticProducer {
    # Source contract only. Verify-Agent4PortableSemanticIndex.ps1 tests the shipped binary separately.
    $project = [xml](Read-Source 'src/DqixDesktop/DqixDesktop.csproj')
    $patterns = @($project.SelectNodes('//Compile[@Include]') | ForEach-Object { $_.GetAttribute('Include').Replace('/','\') })
    $missing = @()
    foreach ($file in 'Semantic\DqixSemanticIndexGenerator.cs','Semantic\DqixSemanticEquipmentItems.cs') {
        if (!@($patterns | Where-Object { $file -like $_ }).Count) { $missing += $file }
    }
    $hostFiles = Get-ChildItem -LiteralPath (Join-Path $Root 'src\DqixDesktop') -Filter '*.cs' -File -Recurse |
        Where-Object { $_.FullName -notmatch '\\(Tests|Semantic|obj|bin)\\' }
    $calls = @($hostFiles | Select-String -Pattern 'DqixSemanticIndexGenerator\s*\.\s*Run\s*\(')
    $clean = Join-Path $run 'clean-build'
    [void][IO.Directory]::CreateDirectory($clean)
    $read = [Dqix.Working.DqixSemanticIndex]::Load($clean, '')
    Check ($read.Status -eq 'missing') 'empty-build reader control'
    Check ($missing.Count -eq 0 -and $calls.Count -gt 0) ("portable producer missing from compile list: $missing; host calls=" + $calls.Count + '; fresh read=' + $read.Status)
}

function Wait-CatalogIdle($Browser) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    while ($Browser.LoadIsBusy -or $Browser.MemberIndexBuilding) {
        [Windows.Forms.Application]::DoEvents()
        if ($clock.ElapsedMilliseconds -gt 15000) { throw 'catalog worker timed out' }
        Start-Sleep -Milliseconds 5
    }
}

function Test-CatalogOrder {
    $build = Join-Path $run 'race'
    [void][IO.Directory]::CreateDirectory($build)
    # Synthetic NARC with one four-byte member named a.bin.
    $buf = New-Object byte[] 71
    foreach ($pair in @{0='NARC';16='BTAF';36='BTNF';53='a.bin';59='GMIF'}.GetEnumerator()) {
        [Text.Encoding]::ASCII.GetBytes($pair.Value).CopyTo($buf, $pair.Key)
    }
    Write-U32 $buf 4 0x0100FFFE
    Write-U32 $buf 8 $buf.Length
    Write-U32 $buf 12 0x00030010
    Write-U32 $buf 20 20
    Write-U32 $buf 24 1
    Write-U32 $buf 32 4
    Write-U32 $buf 40 23
    Write-U32 $buf 44 8
    Write-U32 $buf 48 0x00010000
    $buf[52] = 5
    Write-U32 $buf 63 12
    Write-U32 $buf 67 0x04030201
    $archive = Join-Path $build 'one.narc'
    [IO.File]::WriteAllBytes($archive, $buf)
    Check ([DqixArchiveMemberActions]::Members($archive).Count -eq 1) 'synthetic package has one readable member'
    $browser = New-Object DqixAllFilesBrowser
    $form = New-HiddenHost $browser
    try {
        $reader = $browser.GetType().GetField('MemberIndexReader')
        $browser.MemberIndexReader = [Delegate]::CreateDelegate($reader.FieldType, [DqixArchiveMemberActions].GetMethod('Members'))
        # With a handle, ApplyEntries must marshal to this thread. Delay pumping until after the startup calls.
        $viewer = Read-Source 'src/DqixDesktop/DqixTextureViewer.cs'
        $immediate = $viewer -match 'AllFilesCatalog\.LoadFromRootAsync\([^;]+;\s*AllFilesCatalog\.LoadMemberIndex\('
        $browser.LoadFromRootAsync($build)
        if (!$immediate) { Wait-CatalogIdle $browser }
        $browser.LoadMemberIndex($build)
        Wait-CatalogIdle $browser
        $first = $browser.MemberIndexCount
        $cache = [DqixMemberIndex]::CachePath($build)
        $header = [IO.File]::ReadLines($cache) | Select-Object -First 1
        $identity = [DqixWorkspaceIdentity]::Capture($build)
        $entries = [DqixAllFileEntry[]]@(Get-PrivateField $browser 'allEntries')
        $fingerprint = [DqixWorkspaceIdentity]::PackageFingerprint($entries)
        $packages = [DqixWorkspaceIdentity]::PackageCount($entries)
        Check ($packages -eq 1) 'completed scan must see one package'
        $wanted = [DqixIndexRequirements]::For($identity.Id, $fingerprint, $packages)
        $accepted = [DqixMemberIndex]::Load($cache, $wanted)
        # A second request after the scan is a positive control, not a repair of the first result.
        $browser.LoadMemberIndex($build)
        Wait-CatalogIdle $browser
        Check ($browser.MemberIndexCount -eq 1) ('post-scan control: ' + $browser.MemberIndexStatus)
        Check ($first -eq 1 -and !$accepted.Refused -and $accepted.Members.Count -eq 1) ("startup indexed $first members; cache valid for finished scan=" + !$accepted.Refused + "; after scan=1; first header=$header")
    } finally { $form.Dispose() }
}

function Test-MapWait {
    $viewer = Read-Source 'src/DqixDesktop/DqixTextureViewer.cs'
    $blocks = [regex]::Matches($viewer, '(?s)MapView\.(Geometry|Scene)(?:Task)?Action\s*=\s*delegate.*?\n        \};')
    $blocking = @($blocks | Where-Object { $_.Value -match 'GetAwaiter\(\)\.GetResult\(\)|CancellationToken\.None' })
    Check ($blocks.Count -eq 2) 'map delegate wiring changed; review the two async paths'
    Check ($blocking.Count -eq 0) ('blocking or uncancellable map delegates: ' + (($blocking | ForEach-Object { $_.Groups[1].Value }) -join ', '))
    foreach ($block in $blocks) {
        Check ($block.Value -match 'CancellationToken token' -and $block.Value -match ', token, includeCollision') 'worker receives the operation token'
    }
    $panel = Read-Source 'src/DqixDesktop/Maps/DqixAreaScenes.cs'
    Check ($panel -match 'await ExportSceneToAsync\(dialog.SelectedPath\)' -and $panel -match 'await ExportGeometryToAsync\(dialog.SelectedPath\)') 'both click paths await export'
}

function Test-PrepareWait {
    $viewer = Read-Source 'src/DqixDesktop/DqixTextureViewer.cs'
    $body = [regex]::Match($viewer, '(?s)void OpenPreparationDialog\(\).*?\n    \}').Value
    $start = [DqixTextureViewer].GetMethod('BuildPreparationStartInfo')
    if ($null -ne $start) {
        $argsForChild = $start.Invoke($null, @('C:\Synthetic ROMixture.nds', 'C:\Synthetic Workspace')).Arguments
        Check ($argsForChild -match '(^| )-NoOpen($| )') 'preparation child uses -NoOpen'
        Check ($body -match 'await RunPreparationAsync\(' -and $viewer -match 'await .*Task.Run\(delegate \{ child.WaitForExit\(\); \}\)') 'preparation awaits child exit off the UI thread'
    }
    Check ($body.Length -gt 0) 'preparation handler not located'
    Check ($body -notmatch '\.WaitForExit\(' -and ($body -notmatch '"-Prepare ' -or $body -match '-NoOpen')) 'preparation must release the UI thread and avoid opening a second viewer'
}

function Test-SingleDestination {
    $parent = Join-Path $run 'move-test'
    $dest = Join-Path $parent 'chosen'
    [void][IO.Directory]::CreateDirectory($dest)
    $data = [Text.Encoding]::ASCII.GetBytes(('0123456789abcdef' * 50000))
    if ([DqixCovGapExports].GetField('PublishBeforeMoveHook')) {
        [DqixCovGapExports]::PublishBeforeMoveHook = [Action[string]]{ param($folder) throw 'QA injected publish failure' }
        try {
            $res = [DqixCovGapExports]::ExportConvertedRow('fat:0', 'data/member.bin', 'code', 'CODE', 'member.bin', $data, $null, $dest, [Threading.CancellationToken]::None)
        } finally { [DqixCovGapExports]::PublishBeforeMoveHook = $null }
        Check ($res.Status -eq 'refused' -and $res.Message -match 'QA injected publish failure') ('publish fault not reached: ' + $res.Message)
    } else {
        $block = [Agent4ReviewInjector+MoveBlock]::new($dest)
        try {
            $res = [DqixCovGapExports]::ExportConvertedRow('fat:0', 'data/member.bin', 'code', 'CODE', 'member.bin', $data, $null, $dest, [Threading.CancellationToken]::None)
        } finally { $block.Dispose() }
        Check ($block.Locked -and $res.Status -eq 'refused') ('failed-move injection not exercised: locked=' + $block.Locked + ' ' + $res.Status + ' ' + $res.Message)
    }
    Check ([IO.Directory]::Exists($dest)) ('failed move lost the selected empty folder: ' + $res.Message)
    Check ([IO.Directory]::GetFileSystemEntries($dest).Length -eq 0) 'failed move left content in the selected folder'
    $good = [DqixCovGapExports]::ExportConvertedRow('fat:0', 'data/member.bin', 'code', 'CODE', 'member.bin', $data, $null, $dest, [Threading.CancellationToken]::None)
    Check ($good.Status -eq 'pass' -and [IO.File]::Exists((Join-Path $dest 'provenance.json'))) ('retry into the saved folder failed: ' + $good.Message)
}

function Test-BatchDestination {
    $dest = Join-Path $run 'chosen-empty'
    [void][IO.Directory]::CreateDirectory($dest)
    $data = [byte[]](0..63)
    $rom = Join-Path $romDir 'empty-batch.nds'
    [void](New-SyntheticRom $rom @(,$data))
    $row = New-Row 'fat:0' 'member.unsupported' 'data/member.unsupported' 'unsupported' 'unsupported' 64 (Get-Sha256Bytes $data)
    $page = New-Object 'Dqix.Working.AllFilesPage'
    try {
        $page.SetRomPath($rom)
        $selectedRows = [Dqix.Working.DqixInventoryRow[]]@($row)
        $batch = $page.ExportConvertedBatch($selectedRows, $dest)
        Check ($batch.Written -eq 0 -and $batch.Refused -eq 1 -and $batch.Failed -eq 0) ('zero-write control: ' + $batch.Summary + ' ' + ($batch.Failures -join ', '))
        Check ([IO.Directory]::Exists($dest)) 'zero-write batch removed the selected pre-existing directory'
    } finally { $page.Dispose() }
}

$tests = @(
    @{ Id = 'A'; Name = 'Equipment stage under a separate runtime root'; Function = 'Test-EquipmentStage'; Needs = 'Separate roots with the headless export entry point when present.' },
    @{ Id = 'C'; Name = 'Portable semantic producer'; Function = 'Test-SemanticProducer'; Needs = 'Project and host source contract plus missing-index control. Portable workflow is separate.' },
    @{ Id = 'D'; Name = 'Startup waits for package scan'; Function = 'Test-CatalogOrder'; Needs = 'Hidden host, synthetic one-member archive.' },
    @{ Id = 'E.map'; Name = 'Map export responsiveness'; Function = 'Test-MapWait'; Needs = 'Source contract only.' },
    @{ Id = 'E.prepare'; Name = 'In-app preparation responsiveness'; Function = 'Test-PrepareWait'; Needs = 'Source contract only.' },
    @{ Id = 'F.single'; Name = 'Single export destination ownership'; Function = 'Test-SingleDestination'; Needs = 'Windows rename fault or publish hook, depending on product revision.' },
    @{ Id = 'F.batch'; Name = 'Zero-write batch destination ownership'; Function = 'Test-BatchDestination'; Needs = 'Synthetic ROM and an existing empty folder.' },
    @{ Id = '1.1'; Name = 'ROM handoff and metadata without a source'; Function = 'Test-1_1'; Needs = 'Static handoff check + synthetic ROM; full picker/CLI handoff proof needs the Windows app on Jay screen and a real ROM.' },
    @{ Id = '1.2'; Name = 'Member index cache validation'; Function = 'Test-1_2'; Needs = 'Behavioural cache validation; scan-latch race and real rebuild need a prepared workspace with packages.' },
    @{ Id = '1.3'; Name = 'Converted/hex export bound to row hash'; Function = 'Test-1_3'; Needs = 'Synthetic NDS ROM; texture-member preview refusal not covered here (needs a texture-member row/real ROM).' },
    @{ Id = 'B.single'; Name = 'Same ROM, wrong member hash (single)'; Function = 'Test-BSingle'; Needs = 'Synthetic ROM with a matching positive control.' },
    @{ Id = 'B.batch'; Name = 'Same ROM, wrong member hash (batch)'; Function = 'Test-BBatch'; Needs = 'Synthetic ROM with a matching positive control.' },
    @{ Id = '1.4'; Name = 'Single move failure and batch manifest failure'; Function = 'Test-1_4'; Needs = 'Synthetic ROM + failure injector; user-sentinel folder path needs the Windows app/real workspace.' },
    @{ Id = '2.1'; Name = 'OBJ separate vertex/UV indices and opacity key'; Function = 'Test-2_1'; Needs = 'Fully automated on product writers.' },
    @{ Id = '2.2'; Name = 'glTF sampler wrap priority'; Function = 'Test-2_2'; Needs = 'Fully automated on product material builder; visual mirrored-repeat proof needs Blender with an asymmetric texture.' },
    @{ Id = '2.3'; Name = 'Map export uses selected day phase'; Function = 'Test-2_3'; Needs = 'Source contract only; mixed day/night scene export needs a real map workspace and Blender.' },
    @{ Id = '3.1'; Name = 'Failed rollback keeps journal'; Function = 'Test-3_1'; Needs = 'Source contract only; lock/rollback fault injection and restart need a real preparation kernel build and workspace.' },
    @{ Id = '3.2'; Name = 'Sibling index in preview probe'; Function = 'Test-3_2'; Needs = 'Source contract on probe; AllFilesPage.ReadSiblingSources timing and 104,031-row inventory need the real workspace.' },
    @{ Id = '3.3'; Name = 'Converted batch cap and dispose cancel'; Function = 'Test-3_3'; Needs = 'Synthetic multi-file NDS ROM + hidden WinForms host.' },
    @{ Id = '4.1'; Name = 'Visible geometry flag in preview proof'; Function = 'Test-4_1'; Needs = 'Renderer flag automated; full probe/ledger rebuild needs the real inventory and ROM.' },
    @{ Id = '4.2'; Name = 'Ledger verifier accepts a fixed row'; Function = 'Test-4_2'; Needs = 'Source contract on baseline floor; full improved-ledger run needs the canonical ledger and manifests.' }
)
$wantedIds = @()
if ($null -ne $Test) { foreach ($item in $Test) { foreach ($part in ([string]$item -split ',')) { if ($part.Trim().Length -gt 0) { $wantedIds += $part.Trim() } } } }
$selected = @($tests | Where-Object { $wantedIds.Count -eq 0 -or ($wantedIds -contains $_.Id) })
$results = New-Object 'System.Collections.Generic.List[object]'
$pass = 0; $fail = 0
Write-Output ('COMPILE ' + $compileMs + ' ms; tests root ' + $run)
foreach ($t in $selected) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $status = 'PASS'; $detail = ''
    try {
        & $t.Function
    } catch {
        $status = 'FAIL'
        $detail = $_.Exception.Message
        if ($null -ne $_.Exception.InnerException) { $detail += ' inner=' + $_.Exception.InnerException.Message }
        if ($_.InvocationInfo) { $detail += ' [line ' + $_.InvocationInfo.ScriptLineNumber + ']' }
    }
    $sw.Stop()
    if ($status -eq 'PASS') { $pass++ } else { $fail++ }
    $line = 'TEST ' + $t.Id + ' ' + $status + ' (' + $sw.ElapsedMilliseconds + ' ms) ' + $t.Name
    if ($detail.Length -gt 0) { $line += ' :: ' + $detail }
    Write-Output $line
    Write-Output ('  NEEDS ' + $t.Needs)
    $results.Add([pscustomobject]@{ Id = $t.Id; Status = $status; Detail = $detail })
}
Write-Output ('RESULT total=' + $selected.Count + ' pass=' + $pass + ' fail=' + $fail + ' root=' + $run)
if ($fail -gt 0) { exit 1 }
exit 0
