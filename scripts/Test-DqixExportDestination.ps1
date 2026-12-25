<#
.SYNOPSIS
Runs exporters twice into one destination and shows each refuses the second export.
.DESCRIPTION
Every exporter now goes through DqixExportRules: one validated name, one destination, and a refusal
when that destination already holds the file or the files. This suite asks each exporter for the
same destination twice, then checks three things: the second call throws, the message says the
destination already holds the file or files, and the destination is unchanged.

The rule itself is checked too: a name with a separator or a ".." segment is refused, and a file
where a folder belongs is refused.

  powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Test-DqixExportDestination.ps1
#>
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if ($null -eq ('DqixExportRules' -as [type])) { . (Join-Path $PSScriptRoot 'CompileAll2.ps1') }

$checks = 0
function Assert([bool]$Ok, [string]$Message) { if (-not $Ok) { throw "FAIL: $Message" }; $script:checks++ }
function Refused([scriptblock]$Action) {
    $message = $null
    try { & $Action | Out-Null } catch {
        $message = $_.Exception.Message
        if ($_.Exception.InnerException) { $message += ' ' + $_.Exception.InnerException.Message }
    }
    return $message
}

$run = Join-Path $env:TEMP ('dqix-export-destination-' + [Guid]::NewGuid().ToString('N'))
try {
    [void][IO.Directory]::CreateDirectory($run)

    # The rule: a plain name only, and a destination that holds nothing yet.
    Assert ($null -ne (Refused { [DqixExportRules]::Name('a/b.obj', 'export file name') })) 'a name with a separator must be refused'
    Assert ($null -ne (Refused { [DqixExportRules]::Name('..', 'export file name') })) 'a parent segment must be refused'
    Assert ($null -ne (Refused { [DqixExportRules]::Name('', 'export file name') })) 'an empty name must be refused'
    Assert ([DqixExportRules]::Name('B01M05.model.obj', 'export file name') -ceq 'B01M05.model.obj') 'a plain name must be accepted'
    $heldFolder = Join-Path $run 'held-folder'
    [void][IO.Directory]::CreateDirectory($heldFolder)
    [IO.File]::WriteAllText((Join-Path $heldFolder 'keep.txt'), 'held')
    $ruleRefusal = Refused { [DqixExportRules]::RequireNewFolder($heldFolder) }
    Assert ($null -ne $ruleRefusal) 'a folder that holds files must be refused'
    Assert ($ruleRefusal -match 'already holds files') 'the folder refusal must say the folder already holds files'
    $fileAsFolder = Join-Path $run 'a-file.bin'
    [IO.File]::WriteAllBytes($fileAsFolder, [byte[]](1))
    Assert ($null -ne (Refused { [DqixExportRules]::RequireNewFolder($fileAsFolder) })) 'a file where a folder belongs must be refused'
    $ruleFile = Refused { [DqixExportRules]::RequireNewFile($fileAsFolder, 'export file name') }
    Assert ($null -ne $ruleFile) 'an existing destination file must be refused'
    Assert ($ruleFile -match 'already holds a-file.bin') 'the file refusal must name the file'

    # A minimal text table, built here, so the text exporter runs without a ROM or a workspace.
    function Set-U32([byte[]]$Buffer, [int]$At, [uint32]$Value) { [BitConverter]::GetBytes($Value).CopyTo($Buffer, $At) }
    $table = New-Object byte[] 0x2C
    Set-U32 $table 0 3; Set-U32 $table 4 0x20; Set-U32 $table 8 12; Set-U32 $table 0xC 2
    [Text.Encoding]::ASCII.GetBytes('Hello').CopyTo($table, 0x20)
    [Text.Encoding]::ASCII.GetBytes('World').CopyTo($table, 0x26)
    $tablePath = Join-Path $run 'src\str_en.bin'
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $tablePath))
    [IO.File]::WriteAllBytes($tablePath, $table)

    # Each entry: a name, the destination, and the call. The second call must be refused by the rule.
    $cases = @()
    $textFolder = Join-Path $run 'out-text'
    $cases += @{ Name = 'Text table export'; Destination = $textFolder; Run = { [DqixTextActions]::Export($tablePath, $textFolder) } }

    $rawFolder = Join-Path $run 'out-raw'
    [void][IO.Directory]::CreateDirectory($rawFolder)
    $rawSource = Join-Path $run 'raw-source.bin'
    [IO.File]::WriteAllBytes($rawSource, [byte[]](1, 2, 3, 4))
    $rawTarget = Join-Path $rawFolder 'raw-source.bin'
    $cases += @{ Name = 'Raw file export'; Destination = $rawFolder; Run = { [DqixAllFiles]::CopyVerified($rawSource, $rawTarget) } }

    $researchFile = Join-Path $run 'out-research\research.json'
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $researchFile))
    $cases += @{ Name = 'Research JSON export'; Destination = (Split-Path -Parent $researchFile); Run = { [DqixResearchStore]::ExportJson([DqixResearchStore]::Create(), $researchFile) } }

    foreach ($case in $cases) {
        if (!(Test-Path -LiteralPath $case.Destination)) { [void][IO.Directory]::CreateDirectory($case.Destination) }
        $first = Refused $case.Run
        Assert ($null -eq $first) ("{0} must write the first time, it said: {1}" -f $case.Name, $first)
        $before = @(Get-ChildItem -LiteralPath $case.Destination -Recurse -Force | Sort-Object FullName | ForEach-Object { $_.FullName + '|' + $_.Length })
        Assert ($before.Count -gt 0) ("{0} must write something" -f $case.Name)
        $second = Refused $case.Run
        Assert ($null -ne $second) ("{0} must refuse the second export into the same destination" -f $case.Name)
        Assert ($second -match 'already holds') ("{0} must say the destination already holds something, it said: {1}" -f $case.Name, $second)
        $after = @(Get-ChildItem -LiteralPath $case.Destination -Recurse -Force | Sort-Object FullName | ForEach-Object { $_.FullName + '|' + $_.Length })
        Assert (($before -join "`n") -ceq ($after -join "`n")) ("{0} must leave the destination unchanged when it refuses" -f $case.Name)
        Write-Host ("PASS: {0} wrote once and refused the second export ({1})." -f $case.Name, $second)
    }

    # R3: a ROM named by -RomPath or -Prepare protects the exact file and its containing folder,
    # and only that folder: another folder on the same drive remains an allowed destination.
    $romFolder = Join-Path $run 'rom-folder'
    $siblingFolder = Join-Path $run 'sibling-folder'
    [void][IO.Directory]::CreateDirectory($romFolder)
    [void][IO.Directory]::CreateDirectory($siblingFolder)
    $romFile = Join-Path $romFolder 'dqix.nds'
    [IO.File]::WriteAllBytes($romFile, [byte[]](1, 2, 3))
    [DqixExportRules]::Reset()
    [DqixExportRules]::ProtectRom($romFile)
    $romRefusal = Refused { [DqixExportRules]::RequireNewFile($romFile, 'export file name') }
    Assert ($null -ne $romRefusal) 'the exact ROM file must still be refused'
    Assert ($romRefusal -match 'protected location') 'the exact ROM refusal must name a protected location'
    $parentRefusal = Refused { [DqixExportRules]::RequireNewFolder($romFolder) }
    Assert ($null -ne $parentRefusal) 'the ROM parent folder must be refused as an export destination'
    Assert ($parentRefusal -match 'protected location') 'the ROM parent refusal must name a protected location'
    $insideRefusal = Refused { [DqixExportRules]::RequireNewFolder((Join-Path $romFolder 'nested')) }
    Assert ($null -ne $insideRefusal -and $insideRefusal -match 'protected location') 'a folder inside the ROM parent folder must be refused as an export destination'
    $basketRefusal = Refused { [DqixExportRules+DqixExportBasket]::Create((Join-Path $romFolder 'basket')) }
    Assert ($null -ne $basketRefusal -and $basketRefusal -match 'protected location') 'a basket inside the ROM parent folder must be refused'
    $allowed = [DqixExportRules]::RequireNewFile((Join-Path $siblingFolder 'export.bin'), 'export file name')
    Assert ($allowed -eq (Join-Path $siblingFolder 'export.bin')) 'another folder on the same drive must remain an allowed export destination'
    Assert (-not (Test-Path -LiteralPath (Join-Path $romFolder 'nested')) -and -not (Test-Path -LiteralPath (Join-Path $romFolder 'basket'))) 'refused destinations inside the ROM parent folder must not be created'
    # WAC-07: the parents of the ROM folder are read-only destinations too. A destination folder that
    # is a parent of the ROM folder, or a file written directly into one, is refused; a child folder
    # that is not the ROM folder or above it stays allowed.
    $ancestorFolder = Join-Path $run 'ancestor'
    $ancestorRomFolder = Join-Path $ancestorFolder 'rom'
    [void][IO.Directory]::CreateDirectory($ancestorRomFolder)
    $ancestorRom = Join-Path $ancestorRomFolder 'dqix.nds'
    [IO.File]::WriteAllBytes($ancestorRom, [byte[]](1, 2, 3))
    [DqixExportRules]::Reset()
    [DqixExportRules]::ProtectRom($ancestorRom)
    $aboveFolder = Refused { [DqixExportRules]::RequireNewFolder($ancestorFolder) }
    Assert ($null -ne $aboveFolder) 'a parent folder of the ROM folder must be refused as an export destination'
    Assert ($aboveFolder -match 'read-only' -and $aboveFolder -match 'ROM folder') 'the parent-of-ROM refusal must say the ROM folder and its parents are read-only'
    $aboveFile = Refused { [DqixExportRules]::RequireNewFile((Join-Path $ancestorFolder 'stray.spr'), 'resource export file name') }
    Assert ($null -ne $aboveFile -and $aboveFile -match 'read-only') 'a file written directly into a parent folder of the ROM folder must be refused'
    $grandparent = Join-Path $run 'grand'
    $grandRomFolder = Join-Path $grandparent 'nest\rom'
    [void][IO.Directory]::CreateDirectory($grandRomFolder)
    $grandRom = Join-Path $grandRomFolder 'dqix.nds'
    [IO.File]::WriteAllBytes($grandRom, [byte[]](1, 2, 3))
    [DqixExportRules]::Reset()
    [DqixExportRules]::ProtectRom($grandRom)
    Assert ($null -ne (Refused { [DqixExportRules]::RequireNewFolder((Join-Path $grandparent 'nest')) })) 'a grandparent of the ROM folder must also be refused'
    Assert ($null -ne (Refused { [DqixExportRules]::RequireNewFolder($grandparent) })) 'the top ancestor of the ROM folder must also be refused'
    $besideMessage = $null
    try { [DqixExportRules]::RequireNewFolder((Join-Path $grandparent 'exports')) } catch { $besideMessage = $_.Exception.Message }
    Assert ($null -eq $besideMessage) 'a child folder beside the ROM folder must stay an allowed export destination'
    Assert (-not (Test-Path -LiteralPath (Join-Path $ancestorFolder 'stray.spr'))) 'the refused parent-of-ROM export must not create a file'
    [DqixExportRules]::Reset()
    $programText = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '..\src\DqixDesktop\Program.cs'))
    $protectBlock = [regex]::Match($programText, '(?s)static void ProtectExports\(.*?\n        \}').Value
    Assert ($protectBlock -match '"-RomPath"' -and $protectBlock -match '"-Prepare"' -and $protectBlock -match 'ProtectRom\(') 'ProtectExports must register both -RomPath and -Prepare through ProtectRom'
    Assert ($protectBlock -match 'DQIX_ROM' -and $protectBlock -match 'DQIX_ROM_PATH' -and $protectBlock -match 'GetEnvironmentVariable') 'ProtectExports must also register a ROM named by the environment through ProtectRom'

    Write-Host ("PASS: {0} export destination checks; 3 exporter(s) ran twice into one destination." -f $checks)
}
finally {
    Remove-Item -Recurse -Force $run -ErrorAction SilentlyContinue
}
