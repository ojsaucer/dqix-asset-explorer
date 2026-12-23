<#
.SYNOPSIS
Synthetic portable-map relocation acceptance for the public source index.
.DESCRIPTION
No ROM or game data is used. The fixture authors 268 tiny OBG sources, runs the
real map producer, builds a synthetic validated checkpoint, then moves the complete
workspace to a path with spaces/non-ASCII characters. It exercises plan/apply,
dependent hash updates, rollback, the actual startup script and the actual map
reader. Evidence stays under %TEMP%\opencode and is removed only on success.
#>
[CmdletBinding()]
param()
# Retired 2026-12-10: the release no longer ships or needs the PowerShell launcher and repair script.
Write-Host 'SKIP: retired suite - it tests the PowerShell launcher and repair script, which the release no longer ships.'
exit 0
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run a fresh PowerShell STA process.' }
. "$PSScriptRoot\DqixWorkspace.ps1"
. "$PSScriptRoot\Repair-DqixPreparedWorkspace.ps1"

$script:checks = 0
function Assert([bool]$Ok, [string]$Name) {
    if (!$Ok) { throw "FAIL: $Name" }
    $script:checks++
    Write-Host "PASS: $Name"
}
function Write-Utf8([string]$Path, [string]$Text) {
    $directory = [IO.Path]::GetDirectoryName($Path)
    [void][IO.Directory]::CreateDirectory($directory)
    [IO.File]::WriteAllText($Path, $Text, (New-Object Text.UTF8Encoding($false)))
}
function Hash([string]$Path) { return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash }
function Verify-StageReceipts([string]$Data) {
    if (!('DqixPreparationFiles' -as [type])) {
        Add-Type -Path (Join-Path $PSScriptRoot '..\src\DqixDesktop\Preparation\DqixPreparationFiles.cs')
    }
    foreach ($stage in @('maps', 'library', 'checkpoint')) {
        $directory = switch ($stage) { 'maps' { 'TEXTURE_MAPS' } 'library' { 'TEXTURE_LIBRARY' } 'checkpoint' { 'checkpoint' } }
        $receipt = Get-Content -LiteralPath (Join-Path $Data ('stage-' + $stage + '.json')) -Raw -Encoding UTF8 | ConvertFrom-Json
        [DqixPreparationFiles]::Verify((Join-Path $Data $directory), $Data,
            [string[]]@($receipt.Files | ForEach-Object { $_.Path }),
            [string[]]@($receipt.Files | ForEach-Object { $_.SHA256 }), [Threading.CancellationToken]::None)
        Assert $true "The real stage verifier accepts $stage after relocation with retained backups"
    }
}
function Snapshot([string]$Root) {
    if (!(Test-Path -LiteralPath $Root -PathType Container)) { return '' }
    return (@(Get-ChildItem -LiteralPath $Root -Recurse -File | Sort-Object FullName | ForEach-Object {
        '{0}|{1}|{2}' -f $_.FullName.Substring($Root.Length).TrimStart('\'), $_.Length, (Hash $_.FullName)
    }) -join "`n")
}
function Invoke-TestChild([string]$Script, [string]$Arguments, [int]$TimeoutMs = 240000) {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = Join-Path $PSHOME 'powershell.exe'
    $start.Arguments = '-NoProfile -STA -ExecutionPolicy Bypass -File "' + $Script + '" ' + $Arguments
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $start
    try {
        if (!$process.Start()) { throw 'Child process failed to start.' }
        $out = $process.StandardOutput.ReadToEndAsync()
        $err = $process.StandardError.ReadToEndAsync()
        if (!$process.WaitForExit($TimeoutMs)) {
            $process.Kill()
            throw "Child timed out: $Script"
        }
        [void][Threading.Tasks.Task]::WaitAll([Threading.Tasks.Task[]]@($out, $err), 10000)
        return [pscustomobject]@{ ExitCode = $process.ExitCode; Stdout = $out.Result; Stderr = $err.Result }
    } finally {
        if (!$process.HasExited) { $process.Kill() }
        $process.Dispose()
    }
}
function Pump([scriptblock]$Ready, [int]$Seconds = 60) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    do {
        [Windows.Forms.Application]::DoEvents()
        if (& $Ready) { return }
        if ($clock.Elapsed.TotalSeconds -gt $Seconds) { throw 'Operation timed out.' }
        Start-Sleep -Milliseconds 10
    } while ($true)
}
function ObgBytes([int]$Width = 3, [int]$Height = 2, [int]$Count = 3) {
    $bytes = New-Object byte[] (40 + 32 * $Count + 2 * $Width * $Height)
    $bytes[0] = $Width; $bytes[1] = $Height; $bytes[3] = 0xb5
    for ($i = 0; $i -lt 4; $i++) { $bytes[4 + $i] = ($Count -shr (8 * $i)) -band 255 }
    $bytes[8] = 0xff; $bytes[9] = 0xff
    $bytes[10] = 0x1f; $bytes[11] = 0x80
    $bytes[12] = 0xe0; $bytes[13] = 0x03
    $bytes[14] = 0x00; $bytes[15] = 0x7c
    $bytes[16] = 0x10; $bytes[17] = 0x42
    $bytes[38] = 0xff; $bytes[39] = 0x7f
    return ,$bytes
}
function StageEntries([string]$Root, [string]$Prefix) {
    return @(Get-ChildItem -LiteralPath $Root -File | Sort-Object Name | ForEach-Object {
        [ordered]@{ Path = $Prefix + '\' + $_.Name; SHA256 = (Hash $_.FullName); Bytes = $_.Length }
    })
}
function New-MapFixture {
    param([string]$Run, [string]$Name, [string]$RomSHA256, [switch]$LegacyAbsolute)
    $root = Join-Path $Run $Name
    $scope = Join-Path $root $RomSHA256.Substring(0, 16)
    $data = Join-Path $scope 'b-map-build'
    $maps = Join-Path $data 'TEXTURE_MAPS'
    $library = Join-Path $data 'TEXTURE_LIBRARY'
    $export = Join-Path $data 'TEXTURE_EXPORT\assets'
    $inventoryDirectory = Join-Path $data 'TEXTURE_2D'
    $checkpoint = Join-Path $data 'checkpoint\viewer-checkpoint.json'
    foreach ($directory in @($scope, $data, $export, $inventoryDirectory, $library)) { [void][IO.Directory]::CreateDirectory($directory) }
    Write-Utf8 (Join-Path $scope 'rom-identity.json') ([ordered]@{
        SchemaVersion = 1; Kind = 'dqix-rom-scope'; RomSHA256 = $RomSHA256
    } | ConvertTo-Json)

    $bytes = ObgBytes
    $rows = [Collections.Generic.List[object]]::new()
    for ($i = 0; $i -lt 268; $i++) {
        $name = 'map{0:D4}.obg' -f $i
        $path = Join-Path $export $name
        [IO.File]::WriteAllBytes($path, $bytes)
        $rows.Add([pscustomobject][ordered]@{
            Id = 'd{0:D7}' -f $i
            Source = 'data\pack_lv5\minimap.gp2 > ' + $name
            Path = $path
        })
    }
    $inventory = Join-Path $inventoryDirectory 'files.csv'
    $rows | Export-Csv -LiteralPath $inventory -NoTypeInformation -Encoding UTF8
    & "$PSScriptRoot\Export-DqixMapSources.ps1" -InventoryPath $inventory -OutputPath $maps -DataRoot $data | Out-Null
    if ($LegacyAbsolute) {
        $legacy = @(Import-Csv -LiteralPath (Join-Path $maps 'obg-sources.csv'))
        foreach ($row in $legacy) { $row.SourcePath = Join-Path $data $row.SourcePath }
        $legacy | Export-Csv -LiteralPath (Join-Path $maps 'obg-sources.csv') -NoTypeInformation -Encoding UTF8
    }
    Copy-Item -LiteralPath (Join-Path $maps 'obg-sources.csv') -Destination (Join-Path $library 'obg-sources.csv')

    Write-Utf8 (Join-Path $library 'assets.csv') (
        "AssetId,SourceTexture,PixelHash,Path,Category,Width,Height,OccurrenceCount`r`n" +
        "Asset:map,Synthetic," + ('a' * 64) + ",synthetic.png,test,1,1,0`r`n")
    Write-Utf8 (Join-Path $library 'occurrences.csv') "AssetId,CanonicalPath`r`n"
    Write-Utf8 (Join-Path $library 'candidates.csv') "ImagePath,Source,SourcePath,SourceTexture,Palette,Evidence,Kind,Category,Language,OriginalId`r`n"
    Write-Utf8 (Join-Path $library 'review.csv') '"Source","SourcePath","OriginalId","Reason"' + "`r`n"
    Write-Utf8 (Join-Path $library 'summary.json') '{"Kind":"synthetic-map-fixture","Sources":268}'

    $names = @('assets.csv', 'occurrences.csv', 'candidates.csv', 'review.csv', 'summary.json', 'obg-sources.csv')
    $inputs = [ordered]@{}
    $manifests = @()
    foreach ($file in $names) {
        $hash = Hash (Join-Path $library $file)
        $inputs[$file] = $hash
        $manifests += [ordered]@{ Name = $file; SHA256 = $hash }
    }
    $checkpointObject = [ordered]@{
        SchemaVersion = 1
        Status = 'validated'
        ArtifactValidated = $true
        CoverageAudited = $false
        FullyExported = $false
        PublicationPerformed = $false
        DataWorkspace = $data
        ManifestDirectory = $library
        RomSHA256 = $RomSHA256
        CanonicalAssets = 1
        Occurrences = 0
        PreservedBaselineAssets = 0
        PreservedBaselineOccurrences = 0
        Inputs = $inputs
        Manifests = $manifests
    }
    Write-Utf8 $checkpoint ($checkpointObject | ConvertTo-Json -Depth 8)
    Write-Utf8 (Join-Path $data 'stage-maps.json') ([ordered]@{
        SchemaVersion = 1; Stage = 'maps'; RomSHA256 = $RomSHA256; Fingerprint = 'synthetic-map'
        ActionMilliseconds = 1; TotalMilliseconds = 1; Files = @(StageEntries $maps 'TEXTURE_MAPS')
    } | ConvertTo-Json -Depth 5)
    Write-Utf8 (Join-Path $data 'stage-library.json') ([ordered]@{
        SchemaVersion = 1; Stage = 'library'; RomSHA256 = $RomSHA256; Fingerprint = 'synthetic-map'
        ActionMilliseconds = 1; TotalMilliseconds = 1; Files = @(StageEntries $library 'TEXTURE_LIBRARY')
    } | ConvertTo-Json -Depth 5)
    Write-Utf8 (Join-Path $data 'stage-checkpoint.json') ([ordered]@{
        SchemaVersion = 1; Stage = 'checkpoint'; RomSHA256 = $RomSHA256; Fingerprint = 'synthetic-map'
        ActionMilliseconds = 1; TotalMilliseconds = 1
        Files = @([ordered]@{ Path = 'checkpoint\viewer-checkpoint.json'; SHA256 = (Hash $checkpoint); Bytes = (Get-Item -LiteralPath $checkpoint).Length })
    } | ConvertTo-Json -Depth 5)
    Write-Utf8 (Join-Path $scope 'prepared-workspace.json') ([ordered]@{
        SchemaVersion = 1; Kind = 'dqix-prepared-workspace'; RomSHA256 = $RomSHA256
        Fingerprint = 'synthetic-map'; DataWorkspace = $data; Checkpoint = $checkpoint
        CheckpointSHA256 = (Hash $checkpoint)
    } | ConvertTo-Json -Depth 6)
    return [pscustomobject]@{
        Root = $root; Scope = $scope; Data = $data; Maps = $maps; Library = $library
        Checkpoint = $checkpoint; Pointer = (Join-Path $scope 'prepared-workspace.json'); RomSHA256 = $RomSHA256
    }
}

$run = Join-Path $env:TEMP ('opencode\dqix-portable-map-' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($run)
$rom = 'c' * 64
$bundle = $null
$viewer = $null
$library = $null
try {
    $fixture = New-MapFixture -Run $run -Name 'map A legacy' -RomSHA256 $rom -LegacyAbsolute
    $bundle = Join-Path $run 'synthetic app'
    & "$PSScriptRoot\Build-DqixRelease.ps1" -OutputPath $bundle -SourceOnly | Out-Null
    $resource = Join-Path $fixture.Data 'synthetic-resource.txt'
    [IO.File]::WriteAllText($resource, 'synthetic map acceptance evidence, not game data')
    $resourceHash = Hash $resource
    Write-Utf8 (Join-Path $bundle 'data\dqix-sprite-layout-evidence.json') (@{
        SchemaVersion = 1
        RuntimeResources = @(@{ RelativePath = 'synthetic-resource.txt'; SHA256 = $resourceHash })
        Approvals = @(@{ Source = 'synthetic'; SourceSHA256 = $resourceHash; PixelOrder = 'row-major'; Evidence = 'test fixture' })
    } | ConvertTo-Json -Depth 5)

    $initial = Get-DqixPreparedWorkspaceStatus -Workspace $fixture.Root -RomSHA256 $rom
    Assert ($initial.Status -eq 'Current') "Unmoved legacy fixture was $($initial.Status): $($initial.Reason)"
    $legacyRows = @(Import-Csv -LiteralPath (Join-Path $fixture.Library 'obg-sources.csv'))
    Assert ($legacyRows.Count -eq 268 -and @($legacyRows | Where-Object { [IO.Path]::IsPathRooted($_.SourcePath) }).Count -eq 268) 'Legacy unmoved fixture starts with 268 absolute rows'
    $legacyStartup = Invoke-TestChild (Join-Path $bundle 'Start-DqixTextureViewer.ps1') (
        '-CheckpointPath "' + $fixture.Checkpoint + '" -Workspace "' + (Join-Path $run 'legacy startup workspace') + '" -ValidateOnly')
    Assert ($legacyStartup.ExitCode -eq 0 -and $legacyStartup.Stdout -match 'MapSources\s*:\s*268') "Legacy unmoved launcher validates. Exit=$($legacyStartup.ExitCode) Out=$($legacyStartup.Stdout) Err=$($legacyStartup.Stderr)"

    $oldRoot = $fixture.Root
    $suffix = 'map B relocat' + [char]0x00E9 + 'd ' + [char]0x65E5 + [char]0x672C + [char]0x8A9E
    $movedRoot = Join-Path $run $suffix
    Move-Item -LiteralPath $oldRoot -Destination $movedRoot
    $scope = Join-Path $movedRoot $rom.Substring(0, 16)
    $data = Join-Path $scope 'b-map-build'
    $pointer = Join-Path $scope 'prepared-workspace.json'
    $checkpoint = Join-Path $data 'checkpoint\viewer-checkpoint.json'
    Assert (!(Test-Path -LiteralPath $oldRoot)) 'Test-owned old root is unavailable after the move'

    $beforePlan = Snapshot $run
    $plan = Repair-DqixPreparedWorkspace -Workspace $movedRoot -RomSHA256 $rom
    Assert ($plan.Status -eq 'Relocatable') "Moved plan status was $($plan.Status): $($plan.Reason)"
    Assert ($plan.MapRewrite.Status -eq 'Rewrite' -and $plan.MapRewrite.ChangedRows -eq 268) "Plan map rewrite was $($plan.MapRewrite.Status), changed=$($plan.MapRewrite.ChangedRows)"
    Assert (@($plan.MapRewrite.Files).Count -eq 2 -and @($plan.MapRewrite.ChangedFiles).Count -eq 7) "Plan lists both map copies and all 7 changed files: $(@($plan.MapRewrite.ChangedFiles) -join '; ')"
    Assert ((Snapshot $run) -ceq $beforePlan) 'Plan-only map relocation changed files'
    $blocked = $null
    try { $null = Read-DqixPreparedWorkspace $scope $rom } catch { $blocked = $_.Exception.Message }
    Assert ($null -ne $blocked -and $blocked -match 'relocation is required') 'Old-root reader did not fail closed before apply'

    $applied = Repair-DqixPreparedWorkspace -Workspace $movedRoot -RomSHA256 $rom -Apply
    Assert ($applied.Status -eq 'Current' -and $applied.Applied) "Map relocation apply completed: $($applied.Status) $($applied.Error)"
    Assert (@($applied.Backups).Count -eq 7 -and @($applied.Writes).Count -eq 7) "Apply reported $($applied.Backups.Count) backups / $($applied.Writes.Count) writes"
    foreach ($backup in @($applied.Backups)) { Assert (Test-Path -LiteralPath $backup -PathType Leaf) "Backup present: $backup" }
    Assert (@($applied.Backups | Where-Object { !(Test-DqixInside $_ (Join-Path $scope '.dqix-repair-backups')) }).Count -eq 0) 'All retained backups are outside stage-managed directories'
    Verify-StageReceipts $data
    $pointerJson = Get-Content -LiteralPath $pointer -Raw | ConvertFrom-Json
    Assert ($pointerJson.SchemaVersion -eq 2 -and $pointerJson.DataWorkspaceRelative -eq 'b-map-build') 'Pointer upgraded to workspace-relative v2'

    $mapPath = Join-Path $data 'TEXTURE_MAPS\obg-sources.csv'
    $libraryPath = Join-Path $data 'TEXTURE_LIBRARY\obg-sources.csv'
    Assert ((Hash $mapPath) -ceq (Hash $libraryPath)) 'Map index copies match after repair'
    $rows = @(Import-Csv -LiteralPath $mapPath)
    Assert ($rows.Count -eq 268 -and @($rows | Where-Object { [IO.Path]::IsPathRooted($_.SourcePath) }).Count -eq 0) 'Repaired index contains only relative rows'
    $first = $rows | Select-Object -First 1
    Assert ($first.SourcePath -eq 'TEXTURE_EXPORT\assets\map0000.obg' -and (Hash (Join-Path $data $first.SourcePath)) -ieq $first.SourceSHA256) 'Repaired relative row hash-binds the moved source'
    $checkpointJson = Get-Content -LiteralPath $checkpoint -Raw | ConvertFrom-Json
    $mapManifest = @($checkpointJson.Manifests | Where-Object Name -eq 'obg-sources.csv')
    Assert ($mapManifest.Count -eq 1 -and $mapManifest[0].SHA256 -ieq (Hash $mapPath)) 'Checkpoint manifest hash updated'
    Assert ($checkpointJson.Inputs.'obg-sources.csv' -ieq (Hash $mapPath)) 'Checkpoint Inputs hash updated'
    $mapReceipt = Get-Content -LiteralPath (Join-Path $data 'stage-maps.json') -Raw | ConvertFrom-Json
    $mapReceiptEntry = @($mapReceipt.Files | Where-Object Path -eq 'TEXTURE_MAPS\obg-sources.csv')
    Assert ($mapReceiptEntry.Count -eq 1 -and $mapReceiptEntry[0].SHA256 -ieq (Hash $mapPath)) 'Map stage receipt updated'
    $libraryReceipt = Get-Content -LiteralPath (Join-Path $data 'stage-library.json') -Raw | ConvertFrom-Json
    $libraryReceiptEntry = @($libraryReceipt.Files | Where-Object Path -eq 'TEXTURE_LIBRARY\obg-sources.csv')
    Assert ($libraryReceiptEntry.Count -eq 1 -and $libraryReceiptEntry[0].SHA256 -ieq (Hash $libraryPath)) 'Library stage receipt updated'
    $checkpointReceipt = Get-Content -LiteralPath (Join-Path $data 'stage-checkpoint.json') -Raw | ConvertFrom-Json
    $checkpointReceiptEntry = @($checkpointReceipt.Files | Where-Object Path -eq 'checkpoint\viewer-checkpoint.json')
    Assert ($checkpointReceiptEntry.Count -eq 1 -and $checkpointReceiptEntry[0].SHA256 -ieq (Hash $checkpoint)) 'Checkpoint stage receipt updated'
    Assert ((Read-DqixPreparedWorkspace $scope $rom).Checkpoint -ieq $checkpoint) 'v2 reader resolves the relocated checkpoint'

    $afterApply = Snapshot $run
    $second = Repair-DqixPreparedWorkspace -Workspace $movedRoot -RomSHA256 $rom -Apply
    Assert ($second.Status -eq 'Current' -and !$second.Applied -and @($second.Writes).Count -eq 0) 'Repeated map repair is an idempotent no-op'
    Assert ((Snapshot $run) -ceq $afterApply) 'Repeated map repair changed no files'

    $startup = & "$bundle\Initialize-DqixViewerStartup.ps1" -CheckpointPath $checkpoint -CacheDirectory (Join-Path $run 'reader-cache') -ProgressState ([hashtable]::Synchronized(@{Phase='';Notice=''})) -CancellationToken ([Threading.CancellationToken]::None)
    $library = $startup.Library
    Assert ($startup.Maps.Count -eq 268 -and $library.ModelOptions.Workspace -ieq $data) 'Actual startup exposes the relocated map rows and data root'
    [Windows.Forms.Application]::EnableVisualStyles()
    $viewer = [DqixTextureViewer]::new($library, (Join-Path $run 'selections'))
    $viewer.SuppressErrorDialogs = $true
    $viewer.AttachMaps([Management.Automation.PSObject[]]$startup.Maps)
    $identity = [DqixViewerLibrary]::Field($startup.Maps[0], 'Source')
    $viewer.MapBrowser.SelectSource($identity)
    Pump { $viewer.MapBrowser.PreviewReady -or $viewer.MapBrowser.LastError } 60
    Assert ($viewer.MapBrowser.PreviewReady -and !$viewer.MapBrowser.LastError -and $viewer.MapBrowser.CurrentSource -ceq $identity) "Actual map reader succeeded after relocation: $($viewer.MapBrowser.LastError)"
    Assert ($viewer.MapBrowser.StatusText -match '24 x 16') 'Actual map reader reports the parsed native layout'
    $viewer.Dispose(); $viewer = $null

    function Reject-Row([string]$SourcePath, [string]$Pattern) {
        $row = [pscustomobject][ordered]@{
            Name = 'escape'; Source = 'data\pack_lv5\minimap.gp2 > escape.obg'; SourcePath = $SourcePath
            SourceSHA256 = ('d' * 64); Width = '24'; Height = '16'; TileCount = '3'; Disposition = 'source-preview-only'
        }
        $candidate = [DqixTextureViewer]::new($library, (Join-Path $run ('selections-' + [guid]::NewGuid().ToString('N'))))
        $candidate.SuppressErrorDialogs = $true
        $message = ''
        try { $candidate.AttachMaps([Management.Automation.PSObject[]]@($row)) } catch { $message = $_.Exception.ToString() }
        $candidate.Dispose()
        Assert ($message -match $Pattern) "Map path rejection matched '$Pattern'; got '$message'"
    }
    Reject-Row '..\outside.obg' 'traversal'
    Reject-Row 'C:\outside\map.obg' 'escapes the prepared data workspace'
    Reject-Row 'TEXTURE_EXPORT\..\..\outside.obg' 'traversal'

    $outside = Join-Path $run 'junction target'
    [void][IO.Directory]::CreateDirectory($outside)
    [IO.File]::WriteAllBytes((Join-Path $outside 'junction.obg'), (ObgBytes))
    $junction = Join-Path $data 'junction'
    New-Item -ItemType Junction -Path $junction -Target $outside | Out-Null
    $junctionRow = [pscustomobject][ordered]@{
        Name = 'junction'; Source = 'data\pack_lv5\minimap.gp2 > junction.obg'; SourcePath = 'junction\junction.obg'
        SourceSHA256 = (Hash (Join-Path $outside 'junction.obg')); Width = '24'; Height = '16'; TileCount = '3'; Disposition = 'source-preview-only'
    }
    $junctionViewer = [DqixTextureViewer]::new($library, (Join-Path $run 'selections-junction'))
    $junctionViewer.SuppressErrorDialogs = $true
    $junctionMessage = ''
    try {
        $junctionViewer.AttachMaps([Management.Automation.PSObject[]]@($junctionRow))
        $junctionViewer.MapBrowser.SelectSource($junctionRow.Source)
        Pump { $junctionViewer.MapBrowser.PreviewReady -or $junctionViewer.MapBrowser.LastError } 30
        $junctionMessage = [string]$junctionViewer.MapBrowser.LastError
    } catch {
        $junctionMessage = $_.Exception.ToString()
    }
    Assert ($junctionMessage -match 'reparse') "Reparse escape was rejected before map preview: $junctionMessage"
    $junctionViewer.Dispose()
    [IO.Directory]::Delete($junction)

    $firstSource = Join-Path $data $first.SourcePath
    $originalBytes = [IO.File]::ReadAllBytes($firstSource)
    $tamperViewer = [DqixTextureViewer]::new($library, (Join-Path $run 'selections-tamper'))
    $tamperViewer.SuppressErrorDialogs = $true
    $tamperViewer.AttachMaps([Management.Automation.PSObject[]]$startup.Maps)
    [IO.File]::AppendAllText($firstSource, 'x')
    $tamperViewer.MapBrowser.SelectSource($identity)
    Pump { $tamperViewer.MapBrowser.PreviewReady -or $tamperViewer.MapBrowser.LastError } 30
    Assert (!$tamperViewer.MapBrowser.PreviewReady -and $tamperViewer.MapBrowser.LastError -match 'hash changed') "Tampered map source was rejected: $($tamperViewer.MapBrowser.LastError)"
    $tamperViewer.Dispose()
    [IO.File]::WriteAllBytes($firstSource, $originalBytes)

    $missingViewer = [DqixTextureViewer]::new($library, (Join-Path $run 'selections-missing'))
    $missingViewer.SuppressErrorDialogs = $true
    $missingViewer.AttachMaps([Management.Automation.PSObject[]]$startup.Maps)
    $hidden = $firstSource + '.missing'
    Move-Item -LiteralPath $firstSource -Destination $hidden
    $missingViewer.MapBrowser.SelectSource($identity)
    Pump { $missingViewer.MapBrowser.PreviewReady -or $missingViewer.MapBrowser.LastError } 30
    Assert (!$missingViewer.MapBrowser.PreviewReady -and $missingViewer.MapBrowser.LastError) "Missing map source was rejected: $($missingViewer.MapBrowser.LastError)"
    $missingViewer.Dispose()
    Move-Item -LiteralPath $hidden -Destination $firstSource

    $savedOptions = $library.ModelOptions
    $library.ModelOptions = $null
    $noRootViewer = [DqixTextureViewer]::new($library, (Join-Path $run 'selections-no-root'))
    $noRootViewer.SuppressErrorDialogs = $true
    $absoluteRow = [pscustomobject][ordered]@{
        Name = 'absolute-without-root'; Source = 'data\pack_lv5\minimap.gp2 > absolute.obg'
        SourcePath = $firstSource; SourceSHA256 = (Hash $firstSource)
        Width = '24'; Height = '16'; TileCount = '3'; Disposition = 'source-preview-only'
    }
    $noRootMessage = ''
    try { $noRootViewer.AttachMaps([Management.Automation.PSObject[]]@($absoluteRow)) }
    catch { $noRootMessage = $_.Exception.ToString() }
    $library.ModelOptions = $savedOptions
    $noRootViewer.Dispose()
    Assert ($noRootMessage -match 'requires a prepared data workspace') "Absolute legacy map source without a data root was rejected: $noRootMessage"

    if ($null -ne $library.Catalog) { $library.Catalog.Dispose() }; $library = $null

    $badFixture = New-MapFixture -Run $run -Name 'map C bad manifest' -RomSHA256 $rom
    $badMoved = Join-Path $run 'map C bad manifest moved'
    Move-Item -LiteralPath $badFixture.Root -Destination $badMoved
    $badScope = Join-Path $badMoved $rom.Substring(0, 16)
    $badCheckpoint = Join-Path $badScope 'b-map-build\checkpoint\viewer-checkpoint.json'
    $badJson = Get-Content -LiteralPath $badCheckpoint -Raw | ConvertFrom-Json
    foreach ($entry in @($badJson.Manifests)) { if ($entry.Name -eq 'obg-sources.csv') { $entry.SHA256 = ('d' * 64) } }
    Write-Utf8 $badCheckpoint ($badJson | ConvertTo-Json -Depth 8)
    $badPointer = Join-Path $badScope 'prepared-workspace.json'
    $badPointerJson = Get-Content -LiteralPath $badPointer -Raw | ConvertFrom-Json
    $badPointerJson.CheckpointSHA256 = (Hash $badCheckpoint)
    Write-Utf8 $badPointer ($badPointerJson | ConvertTo-Json -Depth 6)
    $badBefore = Snapshot $badMoved
    $badPlan = Repair-DqixPreparedWorkspace -Workspace $badMoved -RomSHA256 $rom
    Assert ($badPlan.Status -eq 'Relocatable' -and $badPlan.MapRewrite.Status -eq 'Invalid' -and $badPlan.Error) "Bad-map plan was refused: $($badPlan.Status) $($badPlan.MapRewrite.Status) $($badPlan.Error)"
    $badApply = Repair-DqixPreparedWorkspace -Workspace $badMoved -RomSHA256 $rom -Apply
    Assert (!$badApply.Applied -and (Snapshot $badMoved) -ceq $badBefore) 'Bad-map apply wrote no files'

    $deniedFixture = New-MapFixture -Run $run -Name 'map D denied' -RomSHA256 $rom -LegacyAbsolute
    $deniedMoved = Join-Path $run 'map D denied moved'
    Move-Item -LiteralPath $deniedFixture.Root -Destination $deniedMoved
    $deniedScope = Join-Path $deniedMoved $rom.Substring(0, 16)
    $deniedPointer = Join-Path $deniedScope 'prepared-workspace.json'
    $deniedCheckpoint = Join-Path $deniedScope 'b-map-build\checkpoint\viewer-checkpoint.json'
    $deniedPointerBefore = Hash $deniedPointer
    $deniedCheckpointBefore = Hash $deniedCheckpoint
    $deniedItem = Get-Item -LiteralPath $deniedPointer
    $deniedItem.Attributes = $deniedItem.Attributes -bor [IO.FileAttributes]::ReadOnly
    try {
        $denied = Repair-DqixPreparedWorkspace -Workspace $deniedMoved -RomSHA256 $rom -Apply
        Assert (!$denied.Applied -and $denied.Error) 'Read-only pointer denied apply'
        Assert ((Hash $deniedPointer) -ceq $deniedPointerBefore -and (Hash $deniedCheckpoint) -ceq $deniedCheckpointBefore) 'Denied apply preserved pointer and checkpoint bytes'
        Assert (@($denied.Backups).Count -eq 7 -and @($denied.Backups | Where-Object { Test-Path -LiteralPath $_ }).Count -eq 7) 'Denied apply retained all backups'
    } finally {
        $deniedItem.Attributes = 'Normal'
    }
    $retry = Repair-DqixPreparedWorkspace -Workspace $deniedMoved -RomSHA256 $rom -Apply
    Assert ($retry.Status -eq 'Current' -and $retry.Applied) "Retry after denied apply succeeded: $($retry.Error)"

    $partialFixture = New-MapFixture -Run $run -Name 'map E partial copy' -RomSHA256 $rom -LegacyAbsolute
    $partialMoved = Join-Path $run 'map E partial copy moved'
    Move-Item -LiteralPath $partialFixture.Root -Destination $partialMoved
    $partialScope = Join-Path $partialMoved $rom.Substring(0, 16)
    $partialData = Join-Path $partialScope 'b-map-build'
    Remove-Item -LiteralPath (Join-Path $partialData 'TEXTURE_LIBRARY\obg-sources.csv')
    $partialBefore = Snapshot $partialMoved
    $partialPlan = Repair-DqixPreparedWorkspace -Workspace $partialMoved -RomSHA256 $rom
    Assert ($partialPlan.Status -eq 'Relocatable' -and $partialPlan.MapRewrite.Status -eq 'Invalid' -and $partialPlan.Error) "Partial map copy plan was refused: $($partialPlan.Status) $($partialPlan.MapRewrite.Status) $($partialPlan.Error)"
    $partialApply = Repair-DqixPreparedWorkspace -Workspace $partialMoved -RomSHA256 $rom -Apply
    Assert (!$partialApply.Applied -and (Snapshot $partialMoved) -ceq $partialBefore) 'Partial map copy apply wrote no files'

    Remove-Item -LiteralPath (Join-Path $partialData 'TEXTURE_MAPS\obg-sources.csv')
    $bothBefore = Snapshot $partialMoved
    $bothPlan = Repair-DqixPreparedWorkspace -Workspace $partialMoved -RomSHA256 $rom
    Assert ($bothPlan.MapRewrite.Status -eq 'Invalid' -and $bothPlan.Error) "Both missing map copies were refused: $($bothPlan.Error)"
    $bothApply = Repair-DqixPreparedWorkspace -Workspace $partialMoved -RomSHA256 $rom -Apply
    Assert (!$bothApply.Applied -and (Snapshot $partialMoved) -ceq $bothBefore) 'Both missing map copies wrote no files'

    $relativeFixture = New-MapFixture -Run $run -Name 'map F relative rows' -RomSHA256 $rom
    $relativeMoved = Join-Path $run 'map F relative rows moved'
    Move-Item -LiteralPath $relativeFixture.Root -Destination $relativeMoved
    $relativeScope = Join-Path $relativeMoved $rom.Substring(0, 16)
    $relativeData = Join-Path $relativeScope 'b-map-build'
    $relativeCheckpoint = Join-Path $relativeData 'checkpoint\viewer-checkpoint.json'
    $relativeApply = Repair-DqixPreparedWorkspace -Workspace $relativeMoved -RomSHA256 $rom -Apply
    Assert ($relativeApply.Status -eq 'Current' -and $relativeApply.Applied) "Relative-row relocation applied: $($relativeApply.Status) $($relativeApply.Error)"
    $relativeReceipt = Get-Content -LiteralPath (Join-Path $relativeData 'stage-checkpoint.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $relativeEntry = @($relativeReceipt.Files | Where-Object Path -eq 'checkpoint\viewer-checkpoint.json')
    Assert ($relativeEntry.Count -eq 1 -and $relativeEntry[0].SHA256 -ieq (Hash $relativeCheckpoint) -and [long]$relativeEntry[0].Bytes -eq (Get-Item -LiteralPath $relativeCheckpoint).Length) 'Relative-row relocation updated the checkpoint stage receipt'
    $relativePointer = Get-Content -LiteralPath (Join-Path $relativeScope 'prepared-workspace.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    Assert ($relativePointer.SchemaVersion -eq 2 -and $relativePointer.CheckpointSHA256 -ieq (Hash $relativeCheckpoint)) 'Relative-row relocation wrote a matching v2 pointer'
    Verify-StageReceipts $relativeData

    # Abrupt child termination bypasses catch/finally: exercise every commit
    # boundary rather than simulating an ordinary caught exception.
    $crashScript = Join-Path $run 'interrupt-repair.ps1'
    $repairScript = Join-Path $PSScriptRoot 'Repair-DqixPreparedWorkspace.ps1'
    $childText = @'
param([string]$RepairScript,[string]$Root,[string]$Rom,[int]$Boundary,[switch]$Recovery,[string]$Scenario)
. $RepairScript
$script:atomicBytes = (Get-Command Write-DqixAtomicBytes).ScriptBlock
$script:atomicText = (Get-Command Write-DqixAtomicText).ScriptBlock
$script:restoreBackup = (Get-Command Restore-DqixRepairBackup).ScriptBlock
$script:mapPlanner = (Get-Command Get-DqixMapRewritePlan).ScriptBlock
$script:boundaryCount = 0
function Get-DqixMapRewritePlan([string]$DataWorkspace,[string]$OldRoot) {
    $result = & $script:mapPlanner $DataWorkspace $OldRoot
    if ($Scenario -eq 'race' -and $result.Status -eq 'Rewrite') {
        foreach ($file in $result.Files) { [IO.File]::AppendAllText($file, 'intervening-edit') }
    }
    return $result
}
function Restore-DqixRepairBackup([string]$Backup,[string]$Target) {
    & $script:restoreBackup $Backup $Target
    if ($Recovery) {
        $script:boundaryCount++
        if ($script:boundaryCount -eq $Boundary) { [Diagnostics.Process]::GetCurrentProcess().Kill() }
    }
}
function Write-DqixAtomicText([string]$Path,[string]$Text) {
    & $script:atomicText $Path $Text
    if ([IO.Path]::GetFileName($Path) -eq 'repair.recovery.json' -and $Boundary -eq -1) {
        [IO.File]::WriteAllText((Join-Path $Root 'writer-ready.txt'), 'scope mutex held')
        [Threading.Thread]::Sleep(300000)
    }
    if ([IO.Path]::GetFileName($Path) -eq 'repair.recovery.json' -and $Boundary -eq 0) { [Diagnostics.Process]::GetCurrentProcess().Kill() }
}
function Write-DqixAtomicBytes([string]$Path,[byte[]]$Bytes) {
    & $script:atomicBytes $Path $Bytes
    if ($Path -notmatch '\.dqix-repair-backups') {
        $script:boundaryCount++
        if ($script:boundaryCount -eq 1 -and $Scenario -eq 'rollback-third-state') {
            [IO.File]::AppendAllText($Path, 'intervening-edit')
            throw 'Injected failure after an unrelated writer changed the replaced file.'
        }
        if ($script:boundaryCount -eq $Boundary) { [Diagnostics.Process]::GetCurrentProcess().Kill() }
    }
}
$result = Repair-DqixPreparedWorkspace -Workspace $Root -RomSHA256 $Rom -Apply -Recover:$Recovery
if ($Scenario -eq 'race' -and $result.Error -match 'changed during validation') { exit 0 }
if ($Scenario -eq 'rollback-third-state' -and $result.Status -eq 'RecoveryRequired' -and $result.Error -match 'rollback refused') { exit 0 }
throw "Interruption hook did not fire: $($result.Error)"
'@
    Write-Utf8 $crashScript $childText
    foreach ($boundary in 0..7) {
        $crashFixture = New-MapFixture -Run $run -Name "crash$boundary" -RomSHA256 $rom -LegacyAbsolute
        $crashRoot = Join-Path $run "crash$boundary-moved"
        Move-Item -LiteralPath $crashFixture.Root -Destination $crashRoot
        $crashScope = Join-Path $crashRoot $rom.Substring(0, 16)
        $crashData = Join-Path $crashScope 'b-map-build'
        $originals = @{}
        foreach ($file in @('prepared-workspace.json', 'b-map-build\checkpoint\viewer-checkpoint.json', 'b-map-build\TEXTURE_MAPS\obg-sources.csv', 'b-map-build\TEXTURE_LIBRARY\obg-sources.csv', 'b-map-build\stage-maps.json', 'b-map-build\stage-library.json', 'b-map-build\stage-checkpoint.json')) {
            $originals[$file] = Hash (Join-Path $crashScope $file)
        }
        $child = Invoke-TestChild $crashScript ('-RepairScript "' + $repairScript + '" -Root "' + $crashRoot + '" -Rom ' + $rom + ' -Boundary ' + $boundary)
        Assert ($child.ExitCode -ne 0 -and (Test-Path -LiteralPath (Join-Path $crashScope 'repair.recovery.json'))) "Abrupt termination retained the journal at boundary $boundary"
        $pending = Get-DqixPreparedWorkspaceStatus -Workspace $crashRoot -RomSHA256 $rom
        Assert ($pending.Status -eq 'RecoveryRequired') "Pending repair blocks normal status at boundary $boundary"
        $guardMessage = ''
        try { $null = Find-DqixCheckpoint $crashRoot } catch { $guardMessage = $_.Exception.Message }
        Assert ($guardMessage -match 'RecoveryRequired') "Discovery refuses interrupted state at boundary $boundary"
        if ($boundary -eq 7) {
            $detached = Join-Path $crashRoot 'detached-checkpoint.json'
            Copy-Item -LiteralPath (Join-Path $crashData 'checkpoint\viewer-checkpoint.json') -Destination $detached
            $detachedLaunch = Invoke-TestChild (Join-Path $bundle 'Start-DqixTextureViewer.ps1') ('-CheckpointPath "' + $detached + '" -Workspace "' + $crashRoot + '" -ValidateOnly')
            Assert ($detachedLaunch.ExitCode -ne 0 -and $detachedLaunch.Stderr -match 'RecoveryRequired') 'Detached explicit checkpoint cannot bypass pending data-workspace recovery'
            $detachedHelperError = ''
            try {
                $null = & (Join-Path $bundle 'Initialize-DqixViewerStartup.ps1') -CheckpointPath $detached -CacheDirectory (Join-Path $run 'detached-cache') -ProgressState ([hashtable]::Synchronized(@{})) -CancellationToken ([Threading.CancellationToken]::None)
            } catch { $detachedHelperError = $_.Exception.Message }
            Assert ($detachedHelperError -match 'RecoveryRequired') 'Detached helper startup refuses pending referenced data'
        }
        $recoverySnapshot = Snapshot $crashRoot
        $recoveryPlan = Repair-DqixPreparedWorkspace -Workspace $crashRoot -RomSHA256 $rom -Recover
        Assert ($recoveryPlan.RecoveryReady -and !$recoveryPlan.Error) "Recovery validates all original/intended bytes at boundary $boundary`: $($recoveryPlan.Error)"
        Assert ((Snapshot $crashRoot) -ceq $recoverySnapshot) "Recovery planning is read-only at boundary $boundary"
        $refused = Repair-DqixPreparedWorkspace -Workspace $crashRoot -RomSHA256 $rom -Apply
        Assert ($refused.Error -and (Snapshot $crashRoot) -ceq $recoverySnapshot) "Ordinary apply refuses pending journal without mutation at boundary $boundary"
        if ($boundary -eq 4) {
            $tamperTarget = Join-Path $crashData 'TEXTURE_MAPS\obg-sources.csv'
            $untampered = [IO.File]::ReadAllBytes($tamperTarget)
            [IO.File]::AppendAllText($tamperTarget, 'third-state')
            $tamperedSnapshot = Snapshot $crashRoot
            $tamperRecovery = Repair-DqixPreparedWorkspace -Workspace $crashRoot -RomSHA256 $rom -Recover -Apply
            Assert ($tamperRecovery.Error -and (Snapshot $crashRoot) -ceq $tamperedSnapshot) 'Third-state bytes refuse the entire recovery without mutation'
            [IO.File]::WriteAllBytes($tamperTarget, $untampered)
            $journalPath = Join-Path $crashScope 'repair.recovery.json'
            $journalBytes = [IO.File]::ReadAllBytes($journalPath)
            $journalObject = Get-Content -LiteralPath $journalPath -Raw -Encoding UTF8 | ConvertFrom-Json
            $backupPath = Join-Path $crashScope $journalObject.Files[0].Backup
            $backupBytes = [IO.File]::ReadAllBytes($backupPath)
            [IO.File]::AppendAllText($backupPath, 'tamper')
            $badBackupSnapshot = Snapshot $crashRoot
            $badBackup = Repair-DqixPreparedWorkspace -Workspace $crashRoot -RomSHA256 $rom -Recover -Apply
            Assert ($badBackup.Error -and (Snapshot $crashRoot) -ceq $badBackupSnapshot) 'Tampered original backup refuses all recovery writes'
            [IO.File]::WriteAllBytes($backupPath, $backupBytes)
            $journalObject.Files[0].Target = '..\outside.csv'
            Write-Utf8 $journalPath ($journalObject | ConvertTo-Json -Depth 10)
            $outsideSnapshot = Snapshot $crashRoot
            $outsideRecovery = Repair-DqixPreparedWorkspace -Workspace $crashRoot -RomSHA256 $rom -Recover -Apply
            Assert ($outsideRecovery.Error -and (Snapshot $crashRoot) -ceq $outsideSnapshot) 'Traversal journal target refuses all recovery writes'
            [IO.File]::WriteAllBytes($journalPath, $journalBytes)
            $incomplete = Get-Content -LiteralPath $journalPath -Raw -Encoding UTF8 | ConvertFrom-Json
            $incomplete.Files = @($incomplete.Files | Where-Object { [IO.Path]::GetFileName($_.Target) -notlike 'stage-*.json' })
            Write-Utf8 $journalPath ($incomplete | ConvertTo-Json -Depth 10)
            $incompleteSnapshot = Snapshot $crashRoot
            $incompleteRecovery = Repair-DqixPreparedWorkspace -Workspace $crashRoot -RomSHA256 $rom -Recover -Apply
            Assert ($incompleteRecovery.Error -and (Snapshot $crashRoot) -ceq $incompleteSnapshot) 'Removing dependent receipt entries refuses incomplete transaction recovery'
            [IO.File]::WriteAllBytes($journalPath, $journalBytes)
            Write-Utf8 $journalPath '{invalid'
            $malformedSnapshot = Snapshot $crashRoot
            $malformedRecovery = Repair-DqixPreparedWorkspace -Workspace $crashRoot -RomSHA256 $rom -Recover -Apply
            Assert ($malformedRecovery.Error -and (Snapshot $crashRoot) -ceq $malformedSnapshot) 'Malformed journal refuses all recovery writes'
            [IO.File]::WriteAllBytes($journalPath, $journalBytes)
            $recoveryChild = Invoke-TestChild $crashScript ('-RepairScript "' + $repairScript + '" -Root "' + $crashRoot + '" -Rom ' + $rom + ' -Boundary 1 -Recovery')
            Assert ($recoveryChild.ExitCode -ne 0 -and (Test-Path -LiteralPath $journalPath)) 'Interrupted recovery retains its journal'
            $retryPlan = Repair-DqixPreparedWorkspace -Workspace $crashRoot -RomSHA256 $rom -Recover
            Assert ($retryPlan.RecoveryReady -and !$retryPlan.Error) "Partially completed recovery remains safely recoverable: $($retryPlan.Error)"
        }
        $recovered = Repair-DqixPreparedWorkspace -Workspace $crashRoot -RomSHA256 $rom -Recover -Apply
        Assert ($recovered.Recovered -and !$recovered.Error) "Explicit recovery completed at boundary $boundary`: $($recovered.Error)"
        $same = $true
        foreach ($file in $originals.Keys) { if ((Hash (Join-Path $crashScope $file)) -ine $originals[$file]) { $same = $false } }
        Assert $same "Recovery restores all seven files byte-exactly at boundary $boundary"
        $retryRecoverySnapshot = Snapshot $crashRoot
        $retryRecovery = Repair-DqixPreparedWorkspace -Workspace $crashRoot -RomSHA256 $rom -Recover -Apply
        Assert ($retryRecovery.Error -and (Snapshot $crashRoot) -ceq $retryRecoverySnapshot) "Repeated recovery with no journal is a no-write refusal at boundary $boundary"
        $repaired = Repair-DqixPreparedWorkspace -Workspace $crashRoot -RomSHA256 $rom -Apply
        Assert ($repaired.Applied -and $repaired.Status -eq 'Current') "Normal repair succeeds after explicit recovery at boundary $boundary`: $($repaired.Error)"
    }

    $concurrentFixture = New-MapFixture -Run $run -Name 'concurrent' -RomSHA256 $rom -LegacyAbsolute
    $concurrentRoot = Join-Path $run 'concurrent-moved'
    Move-Item -LiteralPath $concurrentFixture.Root -Destination $concurrentRoot
    $writer = [Diagnostics.Process]::new()
    $writer.StartInfo.FileName = Join-Path $PSHOME 'powershell.exe'
    $writer.StartInfo.Arguments = '-NoProfile -ExecutionPolicy Bypass -File "' + $crashScript + '" -RepairScript "' + $repairScript + '" -Root "' + $concurrentRoot + '" -Rom ' + $rom + ' -Boundary -1'
    $writer.StartInfo.UseShellExecute = $false
    $writer.StartInfo.CreateNoWindow = $true
    try {
        [void]$writer.Start()
        Pump { Test-Path -LiteralPath (Join-Path $concurrentRoot 'writer-ready.txt') } 30
        $concurrentSnapshot = Snapshot $concurrentRoot
        $otherRepair = Repair-DqixPreparedWorkspace -Workspace $concurrentRoot -RomSHA256 $rom -Apply
        $otherRecovery = Repair-DqixPreparedWorkspace -Workspace $concurrentRoot -RomSHA256 $rom -Recover -Apply
        Assert ($otherRepair.Error -match 'Another repair/recovery writer' -and $otherRecovery.Error -match 'Another repair/recovery writer') 'Competing repair and recovery writers are refused by the scope mutex'
        Assert ((Snapshot $concurrentRoot) -ceq $concurrentSnapshot) 'Competing writers mutate no files'
    } finally {
        if (!$writer.HasExited) { $writer.Kill(); $writer.WaitForExit() }
        $writer.Dispose()
    }
    $afterWriterExit = Repair-DqixPreparedWorkspace -Workspace $concurrentRoot -RomSHA256 $rom -Recover -Apply
    Assert ($afterWriterExit.Recovered -and !$afterWriterExit.Error) 'Abandoned writer exclusion is recovered without bypassing journal validation'

    foreach ($scenario in @('race', 'rollback-third-state')) {
        $raceFixture = New-MapFixture -Run $run -Name $scenario -RomSHA256 $rom -LegacyAbsolute
        $raceRoot = Join-Path $run ($scenario + '-moved')
        Move-Item -LiteralPath $raceFixture.Root -Destination $raceRoot
        $raceScope = Join-Path $raceRoot $rom.Substring(0, 16)
        $pointerBeforeRace = Hash (Join-Path $raceScope 'prepared-workspace.json')
        $checkpointBeforeRace = Hash (Join-Path $raceScope 'b-map-build\checkpoint\viewer-checkpoint.json')
        $raceChild = Invoke-TestChild $crashScript ('-RepairScript "' + $repairScript + '" -Root "' + $raceRoot + '" -Rom ' + $rom + ' -Boundary 99 -Scenario ' + $scenario)
        Assert ($raceChild.ExitCode -eq 0) "Injected $scenario is refused safely: $($raceChild.Stderr)"
        $raceMap = Join-Path $raceScope 'b-map-build\TEXTURE_MAPS\obg-sources.csv'
        Assert ([IO.File]::ReadAllText($raceMap).EndsWith('intervening-edit')) "$scenario preserves the intervening writer's bytes"
        Assert ((Hash (Join-Path $raceScope 'prepared-workspace.json')) -ceq $pointerBeforeRace -and (Hash (Join-Path $raceScope 'b-map-build\checkpoint\viewer-checkpoint.json')) -ceq $checkpointBeforeRace) "$scenario leaves pointer/checkpoint originals intact"
    }

    Write-Output "PASS: $script:checks portable map relocation checks. Evidence: $run"
} finally {
    if ($null -ne $viewer) { try { $viewer.Dispose() } catch { } }
    if ($null -ne $library -and $null -ne $library.Catalog) { try { $library.Catalog.Dispose() } catch { } }
    Get-ChildItem -LiteralPath $run -Recurse -File -ErrorAction SilentlyContinue | ForEach-Object {
        try { $_.Attributes = 'Normal' } catch { }
    }
    if ($null -eq $viewer -and $null -eq $library -and $env:DQIX_KEEP_MAP_TEST -ne '1') { Remove-Item -LiteralPath $run -Recurse -Force -ErrorAction SilentlyContinue }
    elseif ($env:DQIX_KEEP_MAP_TEST -eq '1') { Write-Host "RETAINED: $run" }
}
