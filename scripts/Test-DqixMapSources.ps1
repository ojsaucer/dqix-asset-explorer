<#
.SYNOPSIS
Tests the public source-level map index against a synthetic complete 268-source corpus.
.DESCRIPTION
Run in a fresh Windows PowerShell 5.1 process. The test writes only a temporary
fixture tree, never production assets. It verifies the exact corpus gate, hash-bound
rows, source-only output, and the fresh-output boundary.
#>
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ('DqixObg' -as [type]) { throw 'Run this script in a fresh PowerShell process.' }
$script:checks = 0
function Assert([string]$Name, [bool]$Condition) {
    if (-not $Condition) { throw "FAIL: $Name" }
    $script:checks++
}
function Reject([string]$Name, [scriptblock]$Action, [string]$Pattern) {
    $exception = $null
    try { & $Action | Out-Null } catch {
        $exception = $_.Exception
        while ($null -ne $exception.InnerException) { $exception = $exception.InnerException }
    }
    Assert $Name ($null -ne $exception -and $exception.Message -match $Pattern)
}
function W16([byte[]]$Bytes, [int]$Offset, [int]$Value) {
    $Bytes[$Offset] = $Value -band 255
    $Bytes[$Offset + 1] = ($Value -shr 8) -band 255
}
function W32([byte[]]$Bytes, [int]$Offset, [long]$Value) {
    for ($i = 0; $i -lt 4; $i++) { $Bytes[$Offset + $i] = ($Value -shr (8 * $i)) -band 255 }
}
function Fixture([int]$Width = 3, [int]$Height = 2, [int]$Count = 3) {
    $bytes = New-Object byte[] (40 + 32 * $Count + 2 * $Width * $Height)
    $bytes[0] = $Width; $bytes[1] = $Height; $bytes[3] = 0xb5
    W32 $bytes 4 $Count
    W16 $bytes 8 0xffff
    W16 $bytes 10 0x801f
    W16 $bytes 12 0x03e0
    W16 $bytes 14 0x7c00
    W16 $bytes 16 0x4210
    W16 $bytes 38 0x7fff
    return ,$bytes
}

if (!$TestRoot) { $TestRoot = Join-Path $env:TEMP ('opencode\dqix-map-sources-test-' + [guid]::NewGuid().ToString('N')) }
$root = [IO.Path]::GetFullPath($TestRoot)
$testFixtureRoot = $root
if (Test-Path -LiteralPath $root) { throw 'Test root must be fresh.' }
[void][IO.Directory]::CreateDirectory($root)
try {
    $inventoryDirectory = Join-Path $root 'TEXTURE_2D'
    $dataRoot = Join-Path $root 'data'
    $assetDirectory = Join-Path $dataRoot 'assets'
    [void][IO.Directory]::CreateDirectory($inventoryDirectory)
    [void][IO.Directory]::CreateDirectory($assetDirectory)
    $inventoryPath = Join-Path $inventoryDirectory 'files.csv'
    $bytes = Fixture
    $rows = [Collections.Generic.List[object]]::new()
    for ($i = 0; $i -lt 268; $i++) {
        $name = 'map{0:D4}.obg' -f $i
        $path = Join-Path $assetDirectory $name
        [IO.File]::WriteAllBytes($path, $bytes)
        $rows.Add([pscustomobject][ordered]@{
            Id = 'd{0:D7}' -f $i
            Source = 'data\pack_lv5\minimap.gp2 > ' + $name
            Path = $path
        })
    }
    $rows | Export-Csv -LiteralPath $inventoryPath -NoTypeInformation -Encoding UTF8
    $output = Join-Path $root 'TEXTURE_MAPS'
    & "$PSScriptRoot\Export-DqixMapSources.ps1" -InventoryPath $inventoryPath -OutputPath $output -DataRoot $dataRoot | Out-Null

    $summary = Get-Content -LiteralPath (Join-Path $output 'summary.json') -Raw | ConvertFrom-Json
    Assert 'summary records the complete source corpus' ($summary.Sources -eq 268)
    Assert 'summary reports no native tile admissions' ($summary.NativeTileTargets -eq 0 -and $summary.NativeAdmissions -eq 0)
    Assert 'summary reports no inspection or replacement previews' ($summary.InspectionPreviews -eq 0 -and $summary.AssembledPreviewsAreReplacementAssets -eq $false)
    Assert 'summary is source-preview-only and binds the inventory' ($summary.Scope -eq 'source-preview-only' -and $summary.SourcePathRoot -eq 'prepared-data-workspace' -and $summary.InventorySHA256 -eq (Get-FileHash -LiteralPath $inventoryPath -Algorithm SHA256).Hash.ToLowerInvariant())

    $index = @(Import-Csv -LiteralPath (Join-Path $output 'obg-sources.csv'))
    Assert 'index has exactly 268 rows' ($index.Count -eq 268)
    Assert 'index has 268 distinct source identities' (@($index | Select-Object -ExpandProperty Source -Unique).Count -eq 268)
    $first = $index | Where-Object { $_.Source -eq 'data\pack_lv5\minimap.gp2 > map0000.obg' } | Select-Object -First 1
    Assert 'first row has the expected source identity and name' ($null -ne $first -and $first.Name -eq 'map0000' -and $first.OriginalId -eq 'TEXTURE_2D:d0000000')
    Assert 'first row is a relative hash-bound source path' (!$([IO.Path]::IsPathRooted($first.SourcePath)) -and $first.SourcePath -eq 'assets\map0000.obg' -and $first.SourceSHA256 -eq (Get-FileHash -LiteralPath (Join-Path $dataRoot $first.SourcePath) -Algorithm SHA256).Hash.ToLowerInvariant())
    Assert 'first row has the parsed native dimensions and tile count' ($first.Width -eq '24' -and $first.Height -eq '16' -and $first.TileCount -eq '3')
    Assert 'first row is source-preview-only with no inspection PNG' ($first.Disposition -eq 'source-preview-only' -and [string]::IsNullOrEmpty($first.PreviewPath))
    Assert 'output contains only the source index and summary' (@(Get-ChildItem -LiteralPath $output -File | Select-Object -ExpandProperty Name | Sort-Object) -join ',' -eq 'obg-sources.csv,summary.json')

    # Current 2D inventories use build-relative paths. The map exporter must
    # resolve these against DataRoot without relying on the process CWD.
    $relativeRows = @($rows | ForEach-Object { [pscustomobject][ordered]@{ Id=$_.Id; Source=$_.Source; Path=('assets\' + [IO.Path]::GetFileName($_.Path)) } })
    $relativeInventory = Join-Path $inventoryDirectory 'relative.csv'
    $relativeRows | Export-Csv -LiteralPath $relativeInventory -NoTypeInformation -Encoding UTF8
    $relativeOutput = Join-Path $root 'TEXTURE_MAPS_RELATIVE'
    & "$PSScriptRoot\Export-DqixMapSources.ps1" -InventoryPath $relativeInventory -OutputPath $relativeOutput -DataRoot $dataRoot | Out-Null
    $relativeIndex = @(Import-Csv -LiteralPath (Join-Path $relativeOutput 'obg-sources.csv'))
    Assert 'current build-relative inventory paths resolve under DataRoot' ($relativeIndex.Count -eq 268 -and $relativeIndex[0].SourcePath -eq 'assets\map0000.obg')

    Reject 'existing output is rejected as non-fresh' {
        & "$PSScriptRoot\Export-DqixMapSources.ps1" -InventoryPath $inventoryPath -OutputPath $output -DataRoot $dataRoot | Out-Null
    } 'must be fresh'
    $incompletePath = Join-Path $inventoryDirectory 'incomplete.csv'
    $rows | Select-Object -First 267 | Export-Csv -LiteralPath $incompletePath -NoTypeInformation -Encoding UTF8
    Reject 'incomplete corpus is rejected' {
        & "$PSScriptRoot\Export-DqixMapSources.ps1" -InventoryPath $incompletePath -OutputPath (Join-Path $root 'TEXTURE_MAPS_INCOMPLETE') -DataRoot $dataRoot | Out-Null
    } '268-source'
    $outside = Join-Path $root 'outside'
    [void][IO.Directory]::CreateDirectory($outside)
    $outsideSource = Join-Path $outside 'outside.obg'
    [IO.File]::WriteAllBytes($outsideSource, $bytes)
    $escapeRows = @($rows)
    $escapeRows[0] = [pscustomobject][ordered]@{ Id = $rows[0].Id; Source = $rows[0].Source; Path = $outsideSource }
    $escapePath = Join-Path $inventoryDirectory 'escape.csv'
    $escapeRows | Export-Csv -LiteralPath $escapePath -NoTypeInformation -Encoding UTF8
    Reject 'source outside the prepared data root is rejected' {
        & "$PSScriptRoot\Export-DqixMapSources.ps1" -InventoryPath $escapePath -OutputPath (Join-Path $root 'TEXTURE_MAPS_ESCAPE') -DataRoot $dataRoot | Out-Null
    } 'escapes the prepared data workspace'
    foreach($field in @('Source','Id')){
        $saved=$rows[1].$field;$rows[1].$field=$rows[0].$field
        $rows | Export-Csv -LiteralPath $inventoryPath -NoTypeInformation -Encoding UTF8
        Reject "duplicate $field is rejected" {
            & "$PSScriptRoot\Export-DqixMapSources.ps1" -InventoryPath $inventoryPath -OutputPath (Join-Path $root ('duplicate-'+$field)) -DataRoot $dataRoot
        } 'duplicate'
        $rows[1].$field=$saved
    }
    $savedPath=$rows[0].Path
    $savedSecondPath=$rows[1].Path
    foreach($duplicatePath in @($savedPath,$savedPath.ToUpperInvariant().Replace('\','/'))){
        $rows[1].Path=$duplicatePath
        $rows | Export-Csv -LiteralPath $inventoryPath -NoTypeInformation -Encoding UTF8
        Reject 'distinct Source and Id cannot reuse a resolved source path' {
            & "$PSScriptRoot\Export-DqixMapSources.ps1" -InventoryPath $inventoryPath -OutputPath (Join-Path $root ([guid]::NewGuid().ToString('N'))) -DataRoot $dataRoot
        } 'duplicate resolved source paths'
    }
    $rows[1].Path=$savedSecondPath
    foreach($bad in @('..\map.obg',($assetDirectory+'\..\assets\map0000.obg'),($assetDirectory+'\NUL.obg'),($assetDirectory+'\COM1.obg'),($assetDirectory+'\CONOUT$.obg'),($assetDirectory+'\LPT'+[char]0xb2+'.obg'),($savedPath+':stream'),('\\?\'+$savedPath))){
        $rows[0].Path=$bad;$rows | Export-Csv -LiteralPath $inventoryPath -NoTypeInformation -Encoding UTF8
        Reject "unsafe source spelling is rejected: $bad" {
            & "$PSScriptRoot\Export-DqixMapSources.ps1" -InventoryPath $inventoryPath -OutputPath (Join-Path $root ([guid]::NewGuid().ToString('N'))) -DataRoot $dataRoot
        } 'not rooted|unsafe path|relative path|local drive'
    }
    $previousCwd=[Environment]::CurrentDirectory
    try{
        [Environment]::CurrentDirectory=$assetDirectory
        foreach($bad in @('C:map0000.obg','\assets\map0000.obg')){
            $rows[0].Path=$bad
            $rows | Export-Csv -LiteralPath $inventoryPath -NoTypeInformation -Encoding UTF8
            Reject "drive/root-relative spelling is rejected: $bad" {
                & "$PSScriptRoot\Export-DqixMapSources.ps1" -InventoryPath $inventoryPath -OutputPath (Join-Path $root ([guid]::NewGuid().ToString('N'))) -DataRoot $dataRoot
            } 'local drive'
        }
    }finally{[Environment]::CurrentDirectory=$previousCwd}
    $rows[0].Path=$savedPath
    $rows | Export-Csv -LiteralPath $inventoryPath -NoTypeInformation -Encoding UTF8
    foreach($kind in @('length','mode','dimensions','tile-count','palette-bank','tile-index')){
        $badBytes=[byte[]]$bytes.Clone()
        switch($kind){
            'length' {$badBytes=[byte[]]($badBytes+0)}
            'mode' {$badBytes[2]=1}
            'dimensions' {$badBytes[0]=0}
            'tile-count' {$badBytes[4]=0}
            'palette-bank' {$badBytes[137]=16}
            'tile-index' {$badBytes[136]=3}
        }
        [IO.File]::WriteAllBytes($savedPath,$badBytes)
        Reject "malformed $kind native layout is rejected" {
            & "$PSScriptRoot\Export-DqixMapSources.ps1" -InventoryPath $inventoryPath -OutputPath (Join-Path $root ('malformed-'+$kind)) -DataRoot $dataRoot
        } 'OBG'
    }
    [IO.File]::WriteAllBytes($savedPath,$bytes)
    $junction=Join-Path $dataRoot 'linked-assets'
    $null=New-Item -ItemType Junction -Path $junction -Target $assetDirectory
    try{
        $rows[0].Path=Join-Path $junction 'map0000.obg'
        $rows | Export-Csv -LiteralPath $inventoryPath -NoTypeInformation -Encoding UTF8
        Reject 'reparse source is rejected' {
            & "$PSScriptRoot\Export-DqixMapSources.ps1" -InventoryPath $inventoryPath -OutputPath (Join-Path $root 'reparse') -DataRoot $dataRoot
        } 'Reparse-point'
    }finally{[IO.Directory]::Delete($junction)}
    # Exercise the repair planner read-only; production repair code remains owned
    # by the transaction/recovery assignment. Both historical Inputs spellings
    # must participate in receipt validation.
    . "$PSScriptRoot\Repair-DqixPreparedWorkspace.ps1"
    # The repair script has top-level scratch variables; keep this test's
    # synthetic root stable when it is dot-sourced for planner assertions.
    $root = $testFixtureRoot
    $mapCopy=Join-Path $dataRoot 'TEXTURE_MAPS\obg-sources.csv'
    $libraryCopy=Join-Path $dataRoot 'TEXTURE_LIBRARY\obg-sources.csv'
    $checkpointPath=Join-Path $dataRoot 'checkpoint\viewer-checkpoint.json'
    foreach($file in @($mapCopy,$libraryCopy,$checkpointPath)){[void][IO.Directory]::CreateDirectory((Split-Path $file -Parent))}
    Copy-Item -LiteralPath (Join-Path $output 'obg-sources.csv') -Destination $mapCopy
    Copy-Item -LiteralPath $mapCopy -Destination $libraryCopy
    $indexHash=(Get-FileHash -LiteralPath $mapCopy -Algorithm SHA256).Hash
    function Save-StageReceipt([string]$Name,[string]$RelativePath,[string]$SourcePath,[string]$Hash){
        if(!$Hash){$Hash=(Get-FileHash -LiteralPath $SourcePath -Algorithm SHA256).Hash}
        @{Files=@(@{Path=$RelativePath;SHA256=$Hash;Bytes=(Get-Item -LiteralPath $SourcePath).Length})} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $dataRoot $Name) -Encoding UTF8
    }
    Save-StageReceipt 'stage-maps.json' 'TEXTURE_MAPS\obg-sources.csv' $mapCopy
    Save-StageReceipt 'stage-library.json' 'TEXTURE_LIBRARY\obg-sources.csv' $libraryCopy
    function Save-Checkpoint($Inputs,[string]$Hash=$indexHash){
        @{Manifests=@(@{Name='obg-sources.csv';SHA256=$Hash});Inputs=$Inputs}|ConvertTo-Json -Depth 6|Set-Content -LiteralPath $checkpointPath -Encoding UTF8
        Save-StageReceipt 'stage-checkpoint.json' 'checkpoint\viewer-checkpoint.json' $checkpointPath
    }
    function Plan {
        $before=@(Get-ChildItem -LiteralPath $dataRoot -Recurse -File | Sort-Object FullName | ForEach-Object {$_.FullName+':'+(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash}) -join '|'
        $plan=Get-DqixMapRewritePlan $dataRoot $dataRoot
        $after=@(Get-ChildItem -LiteralPath $dataRoot -Recurse -File | Sort-Object FullName | ForEach-Object {$_.FullName+':'+(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash}) -join '|'
        Assert 'map planning preserves the complete fixture file set and bytes' ($before -ceq $after)
        return $plan
    }
    foreach($key in @('obg-sources.csv',$libraryCopy)){
        $inputs=@{};$inputs[$key]=$indexHash;Save-Checkpoint $inputs
        Assert "map planner accepts Inputs spelling: $key" ((Plan).Status -eq 'Current')
        $newRoot=Join-Path $root 'relocated-data'
        $checkpointObject=Get-Content -LiteralPath $checkpointPath -Raw | ConvertFrom-Json
        $relocated=Get-DqixRelocatedCheckpointJson $checkpointObject $dataRoot $newRoot ('a'*64) | ConvertFrom-Json
        $expectedKey=if([IO.Path]::IsPathRooted($key)){Join-Path $newRoot 'TEXTURE_LIBRARY\obg-sources.csv'}else{$key}
        Assert "relocation rewrites the map receipt without losing Inputs: $key" ($relocated.Inputs.PSObject.Properties[$expectedKey].Value -eq ('a'*64) -and $relocated.Manifests[0].SHA256 -eq ('a'*64))
        $inputs[$key]='0'*64;Save-Checkpoint $inputs
        $plan=Plan
        Assert "tampered Inputs hash is rejected: $key" ($plan.Status -eq 'Invalid' -and $plan.Reason -match 'Inputs hash')
    }
    Save-Checkpoint @{'obg-sources.csv'=$indexHash} ('0'*64)
    $plan=Plan
    Assert 'tampered checkpoint manifest receipt is rejected' ($plan.Status -eq 'Invalid' -and $plan.Reason -match 'manifest hash')
    Save-Checkpoint @{'obg-sources.csv'=$indexHash}
    foreach($receiptName in @('stage-maps.json','stage-library.json','stage-checkpoint.json')){
        $relativePath=switch($receiptName){'stage-maps.json' {'TEXTURE_MAPS\obg-sources.csv'} 'stage-library.json' {'TEXTURE_LIBRARY\obg-sources.csv'} 'stage-checkpoint.json' {'checkpoint\viewer-checkpoint.json'}}
        $sourcePath=Join-Path $dataRoot $relativePath
        Save-StageReceipt $receiptName $relativePath $sourcePath ('0'*64)
        $plan=Plan
        Assert "tampered $receiptName is rejected" ($plan.Status -eq 'Invalid' -and $plan.Reason -match [regex]::Escape($receiptName))
        Save-StageReceipt $receiptName $relativePath $sourcePath
        $receiptPath=Join-Path $dataRoot $receiptName
        Move-Item -LiteralPath $receiptPath -Destination ($receiptPath+'.held')
        try{
            $plan=Plan
            Assert "missing $receiptName is rejected" ($plan.Status -eq 'Invalid' -and $plan.Reason -match 'missing' -and $plan.Reason -match [regex]::Escape($receiptName))
        }finally{Move-Item -LiteralPath ($receiptPath+'.held') -Destination $receiptPath}
    }
    Save-Checkpoint @{}
    $plan=Plan
    Assert 'missing map Inputs receipt is rejected' ($plan.Status -eq 'Invalid' -and $plan.Reason -match 'Inputs hash')
    Save-Checkpoint @{'obg-sources.csv'=$indexHash}
    Move-Item -LiteralPath $mapCopy -Destination ($mapCopy+'.held')
    Assert 'one missing map index is rejected' ((Plan).Status -eq 'Invalid')
    Move-Item -LiteralPath $libraryCopy -Destination ($libraryCopy+'.held')
    $plan=Plan
    Assert 'both missing map indexes are rejected when the checkpoint records maps' ($plan.Status -eq 'Invalid' -and $plan.Reason -match 'both map index copies are missing')
    Move-Item -LiteralPath ($mapCopy+'.held') -Destination $mapCopy
    Move-Item -LiteralPath ($libraryCopy+'.held') -Destination $libraryCopy
    Assert 'valid map planner state recovers after receipt and missing-index fixtures' ((Plan).Status -eq 'Current')
    # The C# stage owns the same work in the product. Run it through the real stage path
    # (record check, redo, temporary folder) on a synthetic build of this fixture's shape.
    $appDll = Join-Path $PSScriptRoot '..\src\DqixDesktop\bin\Release\net10.0-windows\DQIXAssetExplorer.dll'
    $dotnetHost = Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe'
    if (-not (Test-Path -LiteralPath $appDll -PathType Leaf) -or -not (Test-Path -LiteralPath $dotnetHost -PathType Leaf)) {
        Write-Host 'SKIP: the C# maps stage needs the desktop build; its assertions did not run.'
    }
    else {
        $build = Join-Path $testFixtureRoot 'csharp-build'
        $buildInventoryDirectory = Join-Path $build 'TEXTURE_2D'
        $buildAssets = Join-Path $build 'assets'
        [void][IO.Directory]::CreateDirectory($buildInventoryDirectory)
        [void][IO.Directory]::CreateDirectory($buildAssets)
        $buildRows = [Collections.Generic.List[object]]::new()
        for ($i = 0; $i -lt 268; $i++) {
            $name = 'map{0:D4}.obg' -f $i
            $path = Join-Path $buildAssets $name
            [IO.File]::WriteAllBytes($path, $bytes)
            $buildRows.Add([pscustomobject][ordered]@{ Id = 'd{0:D7}' -f $i; Source = 'data\pack_lv5\minimap.gp2 > ' + $name; Path = $path })
        }
        $buildRows | Export-Csv -LiteralPath (Join-Path $buildInventoryDirectory 'files.csv') -NoTypeInformation -Encoding UTF8
        $previous = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        function Invoke-MapsStage {
            $text = (& $dotnetHost $appDll '-StageMaps' $build '-SourceRoot' $PSScriptRoot 2>&1 | Out-String)
            return [pscustomobject]@{ Text = $text; Exit = $LASTEXITCODE }
        }
        $mapOutput = Join-Path $build 'TEXTURE_MAPS'
        $first = Invoke-MapsStage
        Assert 'C# maps stage prepares the build' ($first.Exit -eq 0 -and $first.Text -match 'STAGE maps executed')
        Assert 'C# maps stage writes only the source index and the summary' (@(Get-ChildItem -LiteralPath $mapOutput -File | Select-Object -ExpandProperty Name | Sort-Object) -join ',' -eq 'obg-sources.csv,summary.json')
        $csharpIndex = @(Import-Csv -LiteralPath (Join-Path $mapOutput 'obg-sources.csv'))
        Assert 'C# maps index has 268 hash-bound rows' ($csharpIndex.Count -eq 268 -and @($csharpIndex | Where-Object { $_.SourceSHA256 -ne (Get-FileHash -LiteralPath (Join-Path $buildAssets ($_.Name + '.obg')) -Algorithm SHA256).Hash.ToLowerInvariant() }).Count -eq 0)
        $firstIndex = (Get-FileHash -LiteralPath (Join-Path $mapOutput 'obg-sources.csv') -Algorithm SHA256).Hash
        $firstSummary = (Get-FileHash -LiteralPath (Join-Path $mapOutput 'summary.json') -Algorithm SHA256).Hash
        Assert 'C# maps stage writes its record' ((Get-Content -LiteralPath (Join-Path $build 'stage-maps.json') -Raw | ConvertFrom-Json).Files.Count -eq 2)
        Assert 'C# maps stage removes its temporary folder on success' (@(Get-ChildItem -LiteralPath $build -Directory -Force -Filter '.maps.staging-*').Count -eq 0)

        $second = Invoke-MapsStage
        Assert 'C# maps stage reuses the verified record without rewriting it' ($second.Exit -eq 0 -and $second.Text -match 'STAGE maps verified')
        Assert 'C# maps reuse leaves both files byte-identical' ((Get-FileHash -LiteralPath (Join-Path $mapOutput 'obg-sources.csv') -Algorithm SHA256).Hash -eq $firstIndex -and (Get-FileHash -LiteralPath (Join-Path $mapOutput 'summary.json') -Algorithm SHA256).Hash -eq $firstSummary)

        Add-Content -LiteralPath (Join-Path $mapOutput 'obg-sources.csv') -Value 'stale'
        $third = Invoke-MapsStage
        Assert 'C# maps stage redoes the stage when the record and the files disagree' ($third.Exit -eq 0 -and $third.Text -match 'redoing maps' -and $third.Text -match 'STAGE maps executed')
        Assert 'C# maps redo restores the recorded bytes' ((Get-FileHash -LiteralPath (Join-Path $mapOutput 'obg-sources.csv') -Algorithm SHA256).Hash -eq $firstIndex)

        # A failed attempt must leave the build as it was: keep the tampered record, break the input.
        Add-Content -LiteralPath (Join-Path $mapOutput 'obg-sources.csv') -Value 'stale'
        $heldSource = Join-Path $buildAssets 'map0000.obg'
        $heldBytes = [IO.File]::ReadAllBytes($heldSource)
        [IO.File]::Delete($heldSource)
        $tampered = (Get-FileHash -LiteralPath (Join-Path $mapOutput 'obg-sources.csv') -Algorithm SHA256).Hash
        try {
            $failed = Invoke-MapsStage
            Assert 'C# maps failure is reported, not hidden' ($failed.Exit -ne 0 -and $failed.Text -match 'Map source file missing')
            Assert 'C# maps failure leaves the previous output untouched' ((Get-FileHash -LiteralPath (Join-Path $mapOutput 'obg-sources.csv') -Algorithm SHA256).Hash -eq $tampered)
            Assert 'C# maps failure removes its temporary folder' (@(Get-ChildItem -LiteralPath $build -Directory -Force -Filter '.maps.staging-*').Count -eq 0)
        }
        finally {
            [IO.File]::WriteAllBytes($heldSource, $heldBytes)
            $ErrorActionPreference = $previous
        }
    }

    Write-Host "Map source tests passed: $script:checks checks."
} finally {
    if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force }
}
