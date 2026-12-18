<#
.SYNOPSIS
Real-data test for nested package containers: LZ10-wrapped NARC open and export, CountOffset
opening by path hint, panel source-id resolution, and named reasons for empty packages and
non-container LZ10 members.
.DESCRIPTION
Runs in Windows PowerShell 5.1 -STA with an explicit universal inventory, prepared workspace and
ROM (or DQIX_UNIVERSAL_INVENTORY / DQIX_WORKSPACE / DQIX_ROM). It materialises only rows named by
the inventory and writes under a temporary test folder; the ROM and workspace are not changed.
#>
[CmdletBinding()]
param(
    [string]$Inventory = '',
    [string]$Workspace = '',
    [string]$Rom = '',
    [string]$TestRoot = ''
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with Windows PowerShell -STA.' }
if (!$Inventory) { $Inventory = $env:DQIX_UNIVERSAL_INVENTORY }
if (!$Workspace) { $Workspace = $env:DQIX_WORKSPACE }
if (!$Rom) { $Rom = $env:DQIX_ROM }
if ([String]::IsNullOrWhiteSpace($Inventory) -or [String]::IsNullOrWhiteSpace($Workspace) -or [String]::IsNullOrWhiteSpace($Rom)) {
    throw 'Real inventory, workspace and ROM are required. Pass -Inventory, -Workspace and -Rom, or set DQIX_UNIVERSAL_INVENTORY, DQIX_WORKSPACE and DQIX_ROM.'
}
foreach ($path in @($Inventory, $Workspace, $Rom)) { if (!(Test-Path -LiteralPath $path)) { throw ('Required input is missing: ' + $path) } }
if (!$TestRoot) { $TestRoot = Join-Path $env:TEMP ('dqix-container-nav-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)) }
$run = [IO.Path]::GetFullPath($TestRoot)
[void][IO.Directory]::CreateDirectory($run)
$stage = Join-Path $run 'stage'; [void][IO.Directory]::CreateDirectory($stage)
if ($null -eq ('DqixPackagePanel' -as [type])) {
    $DqixCompileExtras = @('src/DqixDesktop/Shell/DqixThemedSplit.cs', 'src/DqixDesktop/Shell/AllFilesPage.cs',
        'DqixCensusRules.cs', 'DqixUniversalInventory.cs')
    . (Join-Path $PSScriptRoot 'CompileAll2.ps1')
}

$checks = [Collections.Generic.List[object]]::new()
function Assert([string]$Name, [bool]$Value) {
    $checks.Add([pscustomobject]@{ Test = $Name; Passed = $Value })
    if (!$Value) { throw ('FAIL: ' + $Name) }
}
function Refused([string]$Name, [scriptblock]$Action, [string]$Pattern) {
    $text = $null
    try { & $Action | Out-Null } catch { $text = $_.Exception.Message; if ($_.Exception.InnerException) { $text = $text + ' ' + $_.Exception.InnerException.Message } }
    Assert $Name ($null -ne $text -and $text -match $Pattern)
    return $text
}
function Sha-Bytes([byte[]]$Bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash($Bytes)).Replace('-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}

$inv = [Dqix.Working.DqixUniversalInventoryJson]::Load($Inventory)
$unpacked = Join-Path $Workspace 'UNPACKED'
$session = [DqixResourceAccess]::Open($Rom)
try {
    function Get-Row([string]$Id) {
        $row = $inv.Find($Id)
        if ($null -eq $row) { throw ('Inventory row is missing: ' + $Id) }
        return $row
    }
    function Get-Raw([Dqix.Working.DqixInventoryRow]$Row) {
        $file = [Dqix.Working.DqixAllFilesStore]::MaterializeRow($session, $Row, $Workspace, $stage)
        try { return ,([IO.File]::ReadAllBytes($file)) }
        finally { try { Remove-Item -LiteralPath $file -Force -ErrorAction SilentlyContinue } catch { } }
    }
    function Test-FileHash([string]$Path, [string]$Expected) {
        $hash = Sha-Bytes ([IO.File]::ReadAllBytes($Path))
        return ($hash -ceq $Expected)
    }

    # 1. A real nested NARC stored inside its own LZ10 wrapper (fat:6451!0!1 under enemy.gp2).
    $wrappedRow = Get-Row 'fat:6451!0!1'
    Assert 'The wrapped NARC row is a depth-2 NARC with six members' ($wrappedRow.DetectedFormat -eq 'NARC' -and $wrappedRow.Depth -eq 2 -and $wrappedRow.ChildCount -eq 6)
    $raw = Get-Raw $wrappedRow
    Assert 'The stored row is the LZ10-compressed NARC bytes' ($raw.Length -eq [int]$wrappedRow.Size -and $raw.Length -eq 10104 -and $raw[0] -eq 0x10)
    Assert 'The stored row hash matches the inventory' ((Sha-Bytes $raw) -ceq [string]$wrappedRow.SHA256)
    Assert 'The reader sniffs the wrapped NARC by its decoded header' ([DqixContainerReader]::SniffKindWithPath($wrappedRow.OriginalFilename, $raw, $raw.Length) -eq 'NARC')
    $view = [DqixContainerReader]::Read($raw, $wrappedRow.OriginalFilename, $null)
    Assert 'The reader opens the wrapped NARC with six members' ($view.Kind -eq 'NARC' -and $view.MemberCount -eq 6)
    Assert 'The view records the LZ10 container wrapper' ($view.Wrapper -eq 'LZ10' -and $view.Describe() -match 'LZ10 container wrapper decoded')
    Assert 'The original byte count is still the compressed row size' ($view.FileBytes -eq $raw.Length)
    $children = @($inv.Entries | Where-Object { $_.ParentResourceId -ceq 'fat:6451!0!1' } | Sort-Object { [int]($_.ResourceId.Substring($_.ResourceId.LastIndexOf('!') + 1)) })
    Assert 'The inventory lists six children for the wrapped NARC' ($children.Count -eq 6)
    for ($i = 0; $i -lt $children.Count; $i++) {
        $member = $view.MemberAt($i)
        $child = $children[$i]
        Assert ('Wrapped NARC member {0} matches child name {1}' -f $i, $child.OriginalFilename) ($member.Name -ceq [string]$child.OriginalFilename)
        Assert ('Wrapped NARC member {0} matches child size and hash' -f $i) ($member.Data.Length -eq [int]$child.Size -and (Sha-Bytes $member.Data) -ceq [string]$child.SHA256)
    }
    $origDir = Join-Path $run 'wrapped-original'; [void][IO.Directory]::CreateDirectory($origDir)
    $origOut = $view.ExportOriginalTo($origDir)
    $origFiles = @(Get-ChildItem -LiteralPath $origOut -File -Recurse)
    Assert 'Exporting the original wrapped form writes one file' ($origFiles.Count -eq 1)
    Assert 'The original wrapped export is byte-identical to the stored row' ((Test-FileHash $origFiles[0].FullName ([string]$wrappedRow.SHA256)))

    # 2. Packages panel: open the wrapped NARC, export one member and the original form.
    $panel = [DqixPackagePanel]::new($unpacked)
    try {
        $status = $panel.OpenContainerBytes($wrappedRow.OriginalFilename, $raw, $wrappedRow.ResourceId)
        Assert 'The Packages panel opens the wrapped NARC and keeps its source id' ($panel.SelectedContainer -ne $null -and $panel.SelectedContainer.Kind -eq 'NARC' -and $panel.MemberCount -eq 6 -and $panel.CurrentSourceId -eq 'fat:6451!0!1')
        Assert 'The panel status names the decoded container wrapper' ($status -match 'LZ10 container wrapper decoded' -and $status -match '6 member')
        $memberDir = Join-Path $run 'wrapped-member'; [void][IO.Directory]::CreateDirectory($memberDir)
        $memberOut = $panel.ExportMemberTo(0, $memberDir)
        $memberFiles = @(Get-ChildItem -LiteralPath $memberOut -File -Recurse)
        Assert 'The panel exports one member from the wrapped NARC' ($memberFiles.Count -eq 1 -and $memberFiles[0].Name -ceq 'appear.nsbca')
        Assert 'The exported member matches the first child hash' ((Test-FileHash $memberFiles[0].FullName ([string]$children[0].SHA256)))
    }
    finally { $panel.Dispose() }

    # 3. CountOffset opens by its .pac path hint, and a real non-container LZ10 row is refused by name.
    $countRow = Get-Row 'fat:7514!0'
    $countRaw = Get-Raw $countRow
    Assert 'The CountOffset row is a real nested .pac member' ($countRow.DetectedFormat -eq 'COUNTOFFSET' -and $countRow.ChildCount -eq 17 -and $countRaw.Length -eq [int]$countRow.Size)
    Assert 'The reader sniffs CountOffset only with its path hint' ([DqixContainerReader]::SniffKindWithPath('tdata_fr.pac', $countRaw, $countRaw.Length) -eq 'CountOffset')
    $countPanel = [DqixPackagePanel]::new($unpacked)
    try {
        [void]$countPanel.OpenContainerBytes('tdata_fr.pac', $countRaw, $countRow.ResourceId)
        Assert 'The Packages panel opens the CountOffset with 17 members' ($countPanel.SelectedContainer -ne $null -and $countPanel.SelectedContainer.Kind -eq 'count+offset' -and $countPanel.MemberCount -eq 17 -and $countPanel.CurrentSourceId -eq 'fat:7514!0')
        Assert 'The CountOffset has a child row for member 0' ($inv.Find('fat:7514!0!0') -ne $null)
    }
    finally { $countPanel.Dispose() }
    $lzRow = Get-Row 'fat:4974!0'
    $lzRaw = Get-Raw $lzRow
    Assert 'The non-container LZ10 row starts with the LZ10 flag byte' ($lzRaw.Length -eq [int]$lzRow.Size -and $lzRaw[0] -eq 0x10 -and $lzRow.DetectedFormat -eq 'LZ10')
    Assert 'A non-container LZ10 row is not sniffed as a container' ([DqixContainerReader]::SniffKindWithPath($lzRow.OriginalFilename, $lzRaw, $lzRaw.Length) -eq '')
    $refusal = Refused 'The container reader refuses a non-container LZ10 row by name' { [DqixContainerReader]::Read($lzRaw, $lzRow.OriginalFilename, $null) } 'Expected a NARC, PAC, CountOffset or GPC1 container'

    # 4. Panel source-id resolution for a top-level GPC2 opened by path, then nested PAC navigation.
    $topRow = Get-Row 'fat:42'
    Assert 'bg_cm_ec.gp2 is a top-level GPC2 with one PAC member' ($topRow.DetectedFormat -eq 'GPC2' -and $topRow.ChildCount -eq 1 -and $inv.Find('fat:42!0') -ne $null)
    $script:topPackageRows = @($inv.Entries | Where-Object { $_.Depth -eq 0 -and $_.DetectedFormat -in @('NARC', 'PAC', 'GPC2', 'GPC1', 'COUNTOFFSET') })
    $script:unpackedRoot = $unpacked
    $script:resolverCalls = 0
    $panel = [DqixPackagePanel]::new($unpacked)
    try {
        $panel.SourceIdResolver = [Func[string,string]]{
            param($path)
            $script:resolverCalls++
            $full = [IO.Path]::GetFullPath($path)
            $prefix = [IO.Path]::GetFullPath($script:unpackedRoot).TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
            if (!$full.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) { return '' }
            $relative = $full.Substring($prefix.Length).Replace('\', '/')
            foreach ($candidate in $script:topPackageRows) {
                if (([string]$candidate.OriginalPath).Replace('\', '/') -ieq $relative) { return [string]$candidate.ResourceId }
            }
            return ''
        }
        $loose = Join-Path $unpacked 'data/data/ani/bg_cm_ec.gp2'
        $panel.SelectPackagePath($loose)
        Assert 'Opening the GPC2 by path resolves its inventory source id' ($panel.SelectedPackage -ne $null -and $panel.SelectedPackage.Signature -eq 'GPC2' -and $panel.CurrentSourceId -eq 'fat:42' -and $script:resolverCalls -ge 1)
        Assert 'The GPC2 panel lists its one nested PAC member' ($panel.MemberCount -eq 1 -and $panel.SelectedPackage.Members[0].Name -eq 'bg_cm_ec.pac')
        $nestedDir = Join-Path $run 'nested-pac'; [void][IO.Directory]::CreateDirectory($nestedDir)
        $nestedOut = $panel.ExportMemberTo(0, $nestedDir)
        $nestedFile = Join-Path $nestedOut 'bg_cm_ec.pac'
        Assert 'The GPC2 member export writes the nested PAC' (Test-Path -LiteralPath $nestedFile)
        Assert 'The exported nested PAC matches the inventory child hash' ((Test-FileHash $nestedFile ([string](Get-Row 'fat:42!0').SHA256)))
        [void]$panel.OpenContainerBytes('bg_cm_ec.pac', [IO.File]::ReadAllBytes($nestedFile), 'fat:42!0')
        Assert 'The nested PAC opens in the panel with its own source id' ($panel.SelectedContainer -ne $null -and $panel.SelectedContainer.Kind -eq 'PAC' -and $panel.MemberCount -eq 9 -and $panel.CurrentSourceId -eq 'fat:42!0')
        Assert 'The nested PAC member 0 matches the depth-2 inventory child name' ($panel.SelectedContainer.MemberAt(0).Name -ceq [string](Get-Row 'fat:42!0!0').OriginalFilename)
    }
    finally { $panel.Dispose() }

    # 5. Known named refusals stay visible: the empty GPC2 package and the full-path member container.
    $emptyRow = Get-Row 'fat:6638'
    $emptyRaw = Get-Raw $emptyRow
    Assert 'The empty GPC2 row is raw-exportable and hash-verified' ($emptyRaw.Length -eq [int]$emptyRow.Size -and (Sha-Bytes $emptyRaw) -ceq [string]$emptyRow.SHA256 -and $emptyRow.ChildCount -eq 0)
    $verifierEmpty = [DqixGpcVerifier]::Read($emptyRaw)
    Assert 'The empty GPC2 verifier accepts the zero-member header' ($verifierEmpty.Signature -eq 'GPC2' -and $verifierEmpty.Members.Count -eq 0)
    $emptyPanel = [DqixPackagePanel]::new($unpacked)
    try {
        $emptyPanel.SelectPackagePath((Join-Path $unpacked 'data/data/scenario/D06G0.gp2'))
        Assert 'The empty GPC2 selection stays visible with its named refusal' ($emptyPanel.SelectedPackage -eq $null -and $emptyPanel.LastError -eq 'A package with no members is not a package.' -and $emptyPanel.StatusText -match 'A package with no members is not a package')
    }
    finally { $emptyPanel.Dispose() }
    $pathRow = Get-Row 'fat:5473!1'
    $pathRaw = Get-Raw $pathRow
    $pathView = [DqixContainerReader]::Read($pathRaw, $pathRow.OriginalFilename, $null)
    Assert 'A container with a full build-path member keeps that member visible' ($pathView.Kind -eq 'NARC' -and $pathView.MemberCount -eq 1 -and $pathView.MemberAt(0).Name -match '^G:/')
    Assert 'The full-path member container has a raw-exportable inventory row' ((Sha-Bytes $pathRaw) -ceq [string]$pathRow.SHA256)
    $pathChild = Get-Row 'fat:5473!1!0'
    $pathExportDir = Join-Path $run 'full-path-member'; [void][IO.Directory]::CreateDirectory($pathExportDir)
    $pathExportOut = $pathView.ExportMemberTo(0, $pathExportDir)
    $pathExportFiles = @(Get-ChildItem -LiteralPath $pathExportOut -File -Recurse)
    $pathExportRelative = $pathExportFiles[0].FullName.Substring($pathExportOut.Length)
    Assert 'The full-path member exports one file through a sanitized Windows path' ($pathExportFiles.Count -eq 1 -and $pathExportFiles[0].Name -ceq [IO.Path]::GetFileName([string]$pathChild.OriginalFilename) -and $pathExportRelative.IndexOf(':') -lt 0 -and $pathExportRelative -match 'G_')
    Assert 'The exported full-path member matches the child row size and hash' ($pathExportFiles[0].Length -eq [int]$pathChild.Size -and (Test-FileHash $pathExportFiles[0].FullName ([string]$pathChild.SHA256)))

    [ordered]@{ Status = 'passed'; Assertions = $checks.Count; Inventory = $Inventory; Workspace = $Workspace; Rom = $Rom
        Refusal = $refusal; Checks = $checks.ToArray() } |
        ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding UTF8
    ('PASS: ' + $checks.Count + ' container navigation assertions. Evidence: ' + $run)
}
finally {
    $session.Dispose()
}
