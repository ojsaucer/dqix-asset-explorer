<#
.SYNOPSIS
Regression test for D-01: a staged member under <workspace>\Staging\members\<guid> opens and exports.
.DESCRIPTION
Rom-free test. Builds a tiny synthetic NDS image and a protected workspace, registers the same
export guards the application uses, then proves:
- a Text item and a package member are materialised into a workspace Staging\members\<guid> folder,
  read, opened by the real text and package readers, and exported to a destination outside the workspace;
- the workspace source file and the ROM are unchanged;
- the workspace protected-location refusal still blocks a direct resource export and a non-stage
  folder inside the workspace; only the exact transient stage folder is accepted.
#>
[CmdletBinding()]
param(
    [string]$TestRoot = ''
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Web.Extensions
if ($null -eq ('Dqix.Working.DqixAllFilesRoute' -as [type]) -or $null -eq ('DqixTextActions' -as [type]) -or $null -eq ('DqixPackagePanel' -as [type])) {
    $DqixCompileExtras = @('src/DqixDesktop/Shell/DqixThemedSplit.cs', 'src/DqixDesktop/Shell/AllFilesPage.cs',
        'DqixCensusRules.cs', 'DqixUniversalInventory.cs')
    Push-Location $repo
    try { . (Join-Path $repo 'scripts\CompileAll2.ps1') } finally { Pop-Location }
}

$checks = 0
function Assert([string]$Name, [bool]$Value) {
    if (-not $Value) { throw ('FAIL: ' + $Name) }
    $script:checks++
    Write-Host ('PASS: ' + $Name)
}
function Refused([string]$Name, [scriptblock]$Action, [string]$Pattern) {
    $message = $null
    try { & $Action | Out-Null } catch {
        $message = $_.Exception.Message
        if ($_.Exception.InnerException) { $message += ' | ' + $_.Exception.InnerException.Message }
    }
    Assert ($Name + ' is refused') ($null -ne $message)
    Assert ($Name + ' names the refusal') ($message -match $Pattern)
    if ($null -eq $Pattern) { return $message }
    return $message
}
function Sha([byte[]]$Bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash($Bytes)).Replace('-', '').ToLowerInvariant() } finally { $sha.Dispose() }
}
function Sha-File([string]$Path) { return (Sha ([IO.File]::ReadAllBytes($Path))) }
function New-List { return ,(New-Object 'System.Collections.Generic.List[byte]') }
function Add-U16($l, [long]$v) { $l.Add([byte]($v -band 0xFF)); $l.Add([byte](($v -shr 8) -band 0xFF)) }
function Add-U32($l, [long]$v) {
    $l.Add([byte]($v -band 0xFF)); $l.Add([byte](($v -shr 8) -band 0xFF))
    $l.Add([byte](($v -shr 16) -band 0xFF)); $l.Add([byte](($v -shr 24) -band 0xFF))
}
function Add-Bytes($l, [byte[]]$bytes) { foreach ($b in $bytes) { $l.Add($b) } }
function Add-Ascii($l, [string]$s) { Add-Bytes $l ([Text.Encoding]::ASCII.GetBytes($s)) }
function Set-U32([byte[]]$b, [int]$off, [long]$v) { [Array]::Copy([BitConverter]::GetBytes([int]$v), 0, $b, $off, 4) }
function Align4([long]$v) { return [long](($v + 3) -band -4) }
function New-Narc([string[]]$names, [object[]]$datas) {
    $count = $names.Length
    if ($datas.Length -ne $count) { throw 'NARC fixture name/data count differs.' }
    $payload = New-List
    $entries = New-List
    for ($i = 0; $i -lt $count; $i++) {
        $d = [byte[]]$datas[$i]
        $start = $payload.Count
        Add-Bytes $payload $d
        Add-U32 $entries $start
        Add-U32 $entries $payload.Count
    }
    $btaf = New-List
    Add-Ascii $btaf 'BTAF'; Add-U32 $btaf (12 + 8 * $count); Add-U16 $btaf $count; Add-U16 $btaf 0
    Add-Bytes $btaf $entries.ToArray()
    $namesTable = New-List
    foreach ($n in $names) {
        $nb = [Text.Encoding]::ASCII.GetBytes($n)
        $namesTable.Add([byte]$nb.Length); Add-Bytes $namesTable $nb
    }
    $namesTable.Add([byte]0)
    $btnfData = New-List
    Add-U32 $btnfData 8; Add-U16 $btnfData 0; Add-U16 $btnfData 1
    Add-Bytes $btnfData $namesTable.ToArray()
    $btnf = New-List
    Add-Ascii $btnf 'BTNF'; Add-U32 $btnf (8 + $btnfData.Count); Add-Bytes $btnf $btnfData.ToArray()
    $gmif = New-List
    Add-Ascii $gmif 'GMIF'; Add-U32 $gmif (8 + $payload.Count); Add-Bytes $gmif $payload.ToArray()
    $total = 16 + $btaf.Count + $btnf.Count + $gmif.Count
    $out = New-List
    Add-Ascii $out 'NARC'; Add-U16 $out 0xFFFE; Add-U16 $out 0x0100; Add-U32 $out $total
    Add-U16 $out 0x10; Add-U16 $out 3
    Add-Bytes $out $btaf.ToArray(); Add-Bytes $out $btnf.ToArray(); Add-Bytes $out $gmif.ToArray()
    return ,([byte[]]$out.ToArray())
}
function New-Pac([string[]]$names, [object[]]$datas) {
    $out = New-List
    for ($i = 0; $i -lt $names.Length; $i++) {
        $data = [byte[]]$datas[$i]
        $step = [int](((80 + $data.Length) + 15) -band -16)
        $record = New-Object byte[] $step
        $nb = [Text.Encoding]::ASCII.GetBytes($names[$i])
        [Array]::Copy($nb, 0, $record, 0, $nb.Length)
        Set-U32 $record 64 80; Set-U32 $record 68 $data.Length; Set-U32 $record 72 $step
        [Array]::Copy($data, 0, $record, 80, $data.Length)
        Add-Bytes $out $record
    }
    Add-Bytes $out (New-Object byte[] 80)
    return ,([byte[]]$out.ToArray())
}

$ownRoot = [string]::IsNullOrWhiteSpace($TestRoot)
if ($ownRoot) { $TestRoot = Join-Path $env:TEMP ('dqix-staged-member-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)
$session = $null
$panel = $null
try {
    $ws = Join-Path $run 'workspace'
    $unpacked = Join-Path $ws 'UNPACKED'
    $sourceDir = Join-Path $unpacked 'data'
    [void][IO.Directory]::CreateDirectory($sourceDir)
    [void][IO.Directory]::CreateDirectory((Join-Path $ws 'Staging\members'))
    [void][IO.Directory]::CreateDirectory((Join-Path $ws 'Exports'))
    $outside = Join-Path $run 'out'
    [void][IO.Directory]::CreateDirectory($outside)
    $sourceFile = Join-Path $sourceDir 'source.bin'
    [IO.File]::WriteAllBytes($sourceFile, [Text.Encoding]::ASCII.GetBytes('workspace-source-sentinel'))
    $sourceHashBefore = Sha-File $sourceFile

    # Minimal text table: three records, two strings ("Hello", "World").
    $textBytes = New-Object byte[] 0x2C
    Set-U32 $textBytes 0 3; Set-U32 $textBytes 4 0x20; Set-U32 $textBytes 8 12; Set-U32 $textBytes 0xC 2
    [Text.Encoding]::ASCII.GetBytes('Hello').CopyTo($textBytes, 0x20)
    [Text.Encoding]::ASCII.GetBytes('World').CopyTo($textBytes, 0x26)
    $innerBytes = [Text.Encoding]::ASCII.GetBytes('inner-package-member-0123456789')
    $pacBytes = New-Pac @('inner.bin') @(,$innerBytes)
    $outerNarc = New-Narc @('bg_cm_ec.pac') @(,$pacBytes)
    $genericBytes = [byte[]]@(0x10, 0x20, 0x30, 0x40, 0x50, 0x60, 0x70, 0x80)

    # Synthetic NDS image: fat:0 = text table, fat:1 = NARC holding the PAC, fat:2 = generic bytes.
    $files = @($textBytes, $outerNarc, $genericBytes)
    $fntOff = 0x200; $fntSize = 16; $fatOff = 0x220; $fatSize = 8 * $files.Length
    $dataStart = (Align4 ($fatOff + $fatSize)) + 64
    $total = $dataStart
    foreach ($f in $files) { $total += ([byte[]]$f).Length }
    $rom = New-Object byte[] $total
    [Text.Encoding]::ASCII.GetBytes('DQIXSTAGETEST').CopyTo($rom, 0)
    Set-U32 $rom 0x40 $fntOff; Set-U32 $rom 0x44 $fntSize; Set-U32 $rom 0x48 $fatOff; Set-U32 $rom 0x4C $fatSize
    Set-U32 $rom 0x20 0; Set-U32 $rom 0x2C 0; Set-U32 $rom 0x30 0; Set-U32 $rom 0x3C 0
    Set-U32 $rom 0x50 0; Set-U32 $rom 0x54 0; Set-U32 $rom 0x58 0; Set-U32 $rom 0x5C 0; Set-U32 $rom 0x68 0
    Set-U32 $rom $fntOff 4; Set-U32 $rom ($fntOff + 4) 0x00010000
    $cursor = $dataStart
    for ($i = 0; $i -lt $files.Length; $i++) {
        $bytes = [byte[]]$files[$i]
        Set-U32 $rom ($fatOff + $i * 8) $cursor
        $cursor += $bytes.Length
        Set-U32 $rom ($fatOff + $i * 8 + 4) $cursor
        [Array]::Copy($bytes, 0, $rom, $cursor - $bytes.Length, $bytes.Length)
    }
    $romDir = Join-Path $run 'rom'
    [void][IO.Directory]::CreateDirectory($romDir)
    $romPath = Join-Path $romDir 'fixture.nds'
    [IO.File]::WriteAllBytes($romPath, $rom)
    $romHashBefore = Sha $rom

    function New-Row([string]$Id, [string]$Name, [byte[]]$Bytes, [string]$Category, [string]$Format) {
        $row = [Dqix.Working.DqixInventoryRow]::new()
        $row.ResourceId = $Id
        $row.OriginalFilename = $Name
        $row.Size = [long]$Bytes.Length
        $row.SHA256 = Sha $Bytes
        $row.ResourceCategory = $Category
        $row.DetectedFormat = $Format
        $row.IdentificationStatus = 'identified'
        $row.ParsingStatus = 'parsed'
        $row.ExtractionAvailability = 'on-demand'
        return $row
    }
    $textRow = New-Row 'fat:0' 'triggerD06.bin' $textBytes 'text' 'BIN'
    $pkgRow = New-Row 'fat:1!0' 'bg_cm_ec.pac' $pacBytes 'package' 'PAC'
    $pkgRow.ParentResourceId = 'fat:1'
    $pkgRow.Depth = 1
    $genericRow = New-Row 'fat:2' 'overlay_0007.bin' $genericBytes 'code' 'BIN'

    $textRoute = [Dqix.Working.DqixAllFilesRoute]::Route($textRow)
    $pkgRoute = [Dqix.Working.DqixAllFilesRoute]::Route($pkgRow)
    $genericRoute = [Dqix.Working.DqixAllFilesRoute]::Route($genericRow)
    Assert 'the text row routes to the Text viewer' ($textRoute.HasViewer -and $textRoute.Viewer -eq 'Text')
    Assert 'the package member row routes to the Packages viewer' ($pkgRoute.HasViewer -and $pkgRoute.Viewer -eq 'Packages')
    Assert 'the generic row routes to the Generic inspector' ($genericRoute.IsGenericInspector)

    # The same guards the application registers at startup.
    [DqixExportRules]::Reset()
    [DqixExportRules]::AllowFolder((Join-Path $ws 'Exports'))
    [DqixExportRules]::ProtectFolder($ws)
    [DqixExportRules]::ProtectRom($romPath)

    $session = [DqixResourceAccess]::Open($romPath)

    # The protected workspace still refuses a direct resource export, including into Staging\members.
    $directTarget = Join-Path $sourceDir 'blocked-export.bin'
    Refused 'a direct resource export into the workspace source folder' {
        $session.Extract('fat:0', $directTarget, $ws)
    } 'inside a protected location' | Out-Null
    Assert 'the refused direct export created no file' (-not (Test-Path -LiteralPath $directTarget))
    $directStageFolder = Join-Path $ws ('Staging\members\' + [Guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory($directStageFolder)
    $directStageTarget = Join-Path $directStageFolder 'direct.bin'
    Refused 'a direct resource export into a stage folder' {
        $session.Extract('fat:0', $directStageTarget, $ws)
    } 'inside a protected location' | Out-Null
    Assert 'the refused direct stage export created no file' (-not (Test-Path -LiteralPath $directStageTarget))

    # A non-stage folder inside the workspace is refused by the stage rule.
    Refused 'MaterializeRow into a non-stage workspace folder' {
        [Dqix.Working.DqixAllFilesStore]::MaterializeRow($session, $textRow, $ws, $sourceDir)
    } 'Stage refused' | Out-Null
    Assert 'the refused non-stage materialize wrote nothing' (-not (Test-Path -LiteralPath (Join-Path $sourceDir 'triggerD06.bin')))
    $badNameStage = Join-Path $ws 'Staging\members\not-a-guid'
    [void][IO.Directory]::CreateDirectory($badNameStage)
    Refused 'MaterializeRow into a non-guid stage folder' {
        [Dqix.Working.DqixAllFilesStore]::MaterializeRow($session, $textRow, $ws, $badNameStage)
    } 'Stage refused' | Out-Null

    # 1. Text row: staged copy is readable, opens in the text reader and exports from the staged path.
    $textStage = Join-Path $ws ('Staging\members\' + [Guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory($textStage)
    $stagedText = [Dqix.Working.DqixAllFilesStore]::MaterializeRow($session, $textRow, $ws, $textStage)
    Assert 'the text row stages under workspace Staging\members' ($stagedText.StartsWith($textStage + '\', [StringComparison]::OrdinalIgnoreCase) -and (Test-Path -LiteralPath $stagedText -PathType Leaf))
    Assert 'the staged text bytes match the inventory SHA-256' ((Sha-File $stagedText) -ceq $textRow.SHA256)
    $table = [DqixTextTable]::Read([IO.File]::ReadAllBytes($stagedText), $stagedText)
    Assert 'the staged text member opens in DqixTextTable' ($table.Strings.Count -eq 2 -and $table.Strings -contains 'Hello' -and $table.Strings -contains 'World')
    $textExport = Join-Path $outside 'text-export'
    $textMessage = [DqixTextActions]::Export($stagedText, $textExport)
    Assert 'the staged text member exports from its staged path' ($textMessage -match '^Wrote 2 string' -and (Test-Path -LiteralPath (Join-Path $textExport 'triggerD06.txt') -PathType Leaf) -and ([IO.File]::ReadAllText((Join-Path $textExport 'triggerD06.txt')) -match 'Hello'))
    $textSingle = [Dqix.Working.DqixAllFilesStore]::ExtractSingle($session, $textRow, $ws, (Join-Path $outside 'text-single'))
    Assert 'All Files single export of the text row still writes outside the workspace' ($textSingle.Written -eq 1 -and @($textSingle.Failures).Count -eq 0 -and (Sha-File (Join-Path (Join-Path $outside 'text-single') 'triggerD06.bin')) -ceq $textRow.SHA256)

    # 1b. The GUI passes the prepared build folder as the data workspace while the viewer stages
    # under the runtime workspace root (<root>\Staging\members\<guid>). D-01: that stage must open.
    $buildWs = Join-Path $ws 'b-251d452f2153'
    [void][IO.Directory]::CreateDirectory($buildWs)
    Refused 'MaterializeRow into the build workspace folder itself' {
        [Dqix.Working.DqixAllFilesStore]::MaterializeRow($session, $textRow, $buildWs, $buildWs)
    } 'Stage refused' | Out-Null
    Assert 'the refused build-folder materialize wrote nothing' (-not (Test-Path -LiteralPath (Join-Path $buildWs 'triggerD06.bin')))
    $runtimeStage = Join-Path $ws ('Staging\members\' + [Guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory($runtimeStage)
    $runtimeStaged = [Dqix.Working.DqixAllFilesStore]::MaterializeRow($session, $textRow, $buildWs, $runtimeStage)
    Assert 'a runtime-workspace stage folder opens when the build folder is the data workspace' ($runtimeStaged.StartsWith($runtimeStage + '\', [StringComparison]::OrdinalIgnoreCase) -and (Test-Path -LiteralPath $runtimeStaged -PathType Leaf))
    Assert 'the runtime-workspace staged bytes match the inventory SHA-256' ((Sha-File $runtimeStaged) -ceq $textRow.SHA256)
    $runtimeTable = [DqixTextTable]::Read([IO.File]::ReadAllBytes($runtimeStaged), $runtimeStaged)
    Assert 'the runtime-workspace staged member reads as the text table' ($runtimeTable.Strings.Count -eq 2 -and $runtimeTable.Strings -contains 'Hello')
    $runtimeBuildStage = Join-Path $buildWs 'Staging\members\not-a-guid'
    [void][IO.Directory]::CreateDirectory($runtimeBuildStage)
    Refused 'MaterializeRow under the build workspace into a non-guid stage folder' {
        [Dqix.Working.DqixAllFilesStore]::MaterializeRow($session, $textRow, $buildWs, $runtimeBuildStage)
    } 'Stage refused' | Out-Null

    # 2. Package member: staged PAC is readable, opens in the Packages panel and exports a member.
    $pkgStage = Join-Path $ws ('Staging\members\' + [Guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory($pkgStage)
    $stagedPkg = [Dqix.Working.DqixAllFilesStore]::MaterializeRow($session, $pkgRow, $ws, $pkgStage)
    Assert 'the package member stages under workspace Staging\members' ($stagedPkg.StartsWith($pkgStage + '\', [StringComparison]::OrdinalIgnoreCase) -and (Test-Path -LiteralPath $stagedPkg -PathType Leaf))
    Assert 'the staged package member bytes match the inventory SHA-256' ((Sha-File $stagedPkg) -ceq $pkgRow.SHA256)
    $panel = [DqixPackagePanel]::new($unpacked)
    $pkgStatus = $panel.OpenContainerBytes($pkgRow.OriginalFilename, [IO.File]::ReadAllBytes($stagedPkg), $pkgRow.ResourceId)
    Assert 'the staged package member opens in the Packages panel' ($panel.SelectedContainer -ne $null -and $panel.SelectedContainer.Kind -eq 'PAC' -and $panel.MemberCount -eq 1 -and $pkgStatus -match 'PAC container')
    $pkgParent = Join-Path $outside 'package-export'
    [void][IO.Directory]::CreateDirectory($pkgParent)
    $pkgFolder = $panel.ExportMemberTo(0, $pkgParent)
    $pkgFiles = @(Get-ChildItem -LiteralPath $pkgFolder -File)
    Assert 'the staged package member exports its inner member' ($pkgFiles.Count -eq 1 -and $pkgFiles[0].Name -ceq 'inner.bin' -and (Sha-File $pkgFiles[0].FullName) -ceq (Sha $innerBytes))
    $panel.Dispose(); $panel = $null

    # 3. The workspace source file and the ROM are unchanged.
    Assert 'the workspace source file is unchanged' ((Test-Path -LiteralPath $sourceFile -PathType Leaf) -and (Sha-File $sourceFile) -ceq $sourceHashBefore)
    Assert 'the ROM file is unchanged' ((Sha-File $romPath) -ceq $romHashBefore)

    Write-Host ('PASS: {0} staged-member access checks.' -f $checks)
}
finally {
    if ($panel -ne $null) { try { $panel.Dispose() } catch { } }
    if ($session -ne $null) { try { $session.Dispose() } catch { } }
    [DqixExportRules]::Reset()
    if ($ownRoot -and (Test-Path -LiteralPath $run)) { try { Remove-Item -LiteralPath $run -Recurse -Force } catch { } }
}
