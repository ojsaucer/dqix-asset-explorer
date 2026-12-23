[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$ConfirmPreference = 'None'

$checks = 0
function Assert([bool]$Ok, [string]$Message) {
    if (!$Ok) { throw "FAIL: $Message" }
    $script:checks++
}
function HashText([string]$Text) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($Text)))).Replace('-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}
function New-List { return ,(New-Object 'System.Collections.Generic.List[byte]') }
function Add-U16($l, [int]$v) { $l.Add([byte]($v -band 0xFF)); $l.Add([byte](($v -shr 8) -band 0xFF)) }
function Add-U32($l, [long]$v) {
    $l.Add([byte]($v -band 0xFF)); $l.Add([byte](($v -shr 8) -band 0xFF))
    $l.Add([byte](($v -shr 16) -band 0xFF)); $l.Add([byte](($v -shr 24) -band 0xFF))
}
function Add-Ascii($l, [string]$s) { foreach ($b in [Text.Encoding]::ASCII.GetBytes($s)) { $l.Add($b) } }
function Add-Bytes($l, [byte[]]$bytes) { foreach ($b in $bytes) { $l.Add($b) } }
function Align4([int]$v) { return (($v + 3) -band -4) }

function New-Narc([string[]]$names, [object[]]$datas) {
    $count = $names.Length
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
    Add-Ascii $btaf 'BTAF'
    Add-U32 $btaf (12 + 8 * $count)
    Add-U16 $btaf $count
    Add-U16 $btaf 0
    Add-Bytes $btaf $entries.ToArray()
    $namesTable = New-List
    foreach ($n in $names) {
        $nb = [Text.Encoding]::ASCII.GetBytes($n)
        $namesTable.Add([byte]$nb.Length)
        Add-Bytes $namesTable $nb
    }
    $namesTable.Add([byte]0)
    $btnfData = New-List
    Add-U32 $btnfData 8
    Add-U16 $btnfData 0
    Add-U16 $btnfData 1
    Add-Bytes $btnfData $namesTable.ToArray()
    $btnf = New-List
    Add-Ascii $btnf 'BTNF'
    Add-U32 $btnf (8 + $btnfData.Count)
    Add-Bytes $btnf $btnfData.ToArray()
    $gmif = New-List
    Add-Ascii $gmif 'GMIF'
    Add-U32 $gmif (8 + $payload.Count)
    Add-Bytes $gmif $payload.ToArray()
    $total = 16 + $btaf.Count + $btnf.Count + $gmif.Count
    $out = New-List
    Add-Ascii $out 'NARC'
    Add-U16 $out 0xFFFE
    Add-U16 $out 0x0100
    Add-U32 $out $total
    Add-U16 $out 0x10
    Add-U16 $out 3
    Add-Bytes $out $btaf.ToArray()
    Add-Bytes $out $btnf.ToArray()
    Add-Bytes $out $gmif.ToArray()
    return ,([byte[]]$out.ToArray())
}

function New-Lz10([byte[]]$payload) {
    $l = New-List
    $l.Add([byte]0x10)
    $n = $payload.Length
    $l.Add([byte]($n -band 0xFF)); $l.Add([byte](($n -shr 8) -band 0xFF)); $l.Add([byte](($n -shr 16) -band 0xFF))
    $pos = 0
    while ($pos -lt $n) {
        $l.Add([byte]0)
        for ($j = 0; $j -lt 8 -and $pos -lt $n; $j++) { $l.Add($payload[$pos]); $pos++ }
    }
    return ,([byte[]]$l.ToArray())
}

function New-Gpc1([string]$name, [byte[]]$data) {
    $nb = [Text.Encoding]::ASCII.GetBytes($name)
    $names = New-List
    Add-Bytes $names $nb
    $names.Add([byte]0)
    $namesOffset = 32
    $dataOffset = Align4 ($namesOffset + $names.Count)
    $l = New-List
    Add-Ascii $l 'GPC1'
    Add-U16 $l 1
    Add-U16 $l 5
    Add-U16 $l ($namesOffset / 4)
    Add-U16 $l ($dataOffset / 4)
    Add-U16 $l 0
    Add-U16 $l 0
    Add-U32 $l ($data.Length / 4)
    Add-U32 $l ([DqixGpcVerifier]::NameCRC([byte[]]$nb))
    Add-U32 $l 0
    Add-U32 $l $data.Length
    Add-Bytes $l $names.ToArray()
    while ($l.Count -lt $dataOffset) { $l.Add([byte]0) }
    Add-Bytes $l $data
    return ,([byte[]]$l.ToArray())
}

function New-PackedGp1([byte[]]$decoded) {
    $length = $decoded.Length
    $prefix = [uint32](($length -shl 3) -bor 1)
    $l = New-List
    Add-U32 $l $prefix
    $pos = 0
    while ($pos -lt $length) {
        $l.Add([byte]0)
        for ($j = 0; $j -lt 8 -and $pos -lt $length; $j++) { $l.Add($decoded[$pos]); $pos++ }
    }
    return ,([byte[]]$l.ToArray())
}

try {
    Add-Type -Path @(
        (Join-Path $PSScriptRoot '..\src\DqixDesktop\Preparation\DqixPreparationCache.cs'),
        (Join-Path $PSScriptRoot '..\src\DqixDesktop\Preparation\PreparationPaths.cs'),
        (Join-Path $PSScriptRoot '..\src\DqixDesktop\Preparation\StageResources.cs'),
        (Join-Path $PSScriptRoot '..\src\DqixDesktop\Preparation\TextureStage.cs'),
        (Join-Path $PSScriptRoot '..\src\DqixDesktop\Containers\DqixLzDecompressor.cs'),
        (Join-Path $PSScriptRoot '..\src\DqixDesktop\Export\DqixExportRules.cs'),
        (Join-Path $PSScriptRoot '..\src\DqixDesktop\Containers\DqixGpcVerifier.cs'),
        (Join-Path $PSScriptRoot '..\src\DqixDesktop\Containers\DqixAssetContainers.cs'),
        (Join-Path $PSScriptRoot '..\src\DqixDesktop\Containers\DqixNarc.cs'),
        (Join-Path $PSScriptRoot '..\src\DqixDesktop\Containers\DqixGp2Extractor.cs'),
        (Join-Path $PSScriptRoot '..\src\DqixDesktop\Containers\DqixArchiveExtraction.cs')
    ) -ReferencedAssemblies @('System.Core', 'System.Web.Extensions', 'System.Drawing') -ErrorAction Stop
} catch {
    throw ("Texture stage wiring compile failed: " + $_.Exception.ToString())
}

$tablePath = Join-Path $PSScriptRoot '..\data\dqix-preparation-stages.json'
$table = Get-Content -LiteralPath $tablePath -Raw -Encoding UTF8 | ConvertFrom-Json
$stageRow = @($table.Stages | Where-Object { $_.Name -ceq 'textures' })[0]
$stageNames = @(@($stageRow.Files) + @($stageRow.Bodies) + @($stageRow.Scripts) + @($stageRow.Tools))
function New-VersionMap([hashtable]$Overrides) {
    $map = New-Object 'System.Collections.Generic.Dictionary[string,string]' ([StringComparer]::Ordinal)
    foreach ($name in $stageNames) {
        $value = HashText ('synthetic:' + $name)
        if ($Overrides -and $Overrides.ContainsKey($name)) { $value = [string]$Overrides[$name] }
        $map[$name] = $value
    }
    return $map
}
function Use-Map([hashtable]$Overrides) {
    [Dqix.Preparation.DqixStageResourceSession]::UseDependencyHashes((New-VersionMap $Overrides), $PSScriptRoot)
}

function New-Fixture([string]$Build, [switch]$NoDuplicate, [string]$ExtraArchive) {
    $data = Join-Path $Build 'UNPACKED\data'
    [void][IO.Directory]::CreateDirectory((Join-Path $data 'sub'))
    [IO.File]::WriteAllText((Join-Path $data 'plain.bin'), 'hello plain')
    [IO.File]::WriteAllText((Join-Path $data 'song.sdat'), 'not audio bytes')
    $nitro = [Text.Encoding]::ASCII.GetBytes('BMD0' + [char]1 + [char]2 + [char]3 + [char]4)
    [IO.File]::WriteAllBytes((Join-Path $data 'packed.nsbmd'), (New-Lz10 $nitro))
    $mainBytes = New-Narc @('alpha.bin', 'beta.bin') @([Text.Encoding]::ASCII.GetBytes('alpha-data'), [Text.Encoding]::ASCII.GetBytes('beta-data'))
    [IO.File]::WriteAllBytes((Join-Path $data 'main.narc'), $mainBytes)
    if (!$NoDuplicate) { [IO.File]::WriteAllBytes((Join-Path $data 'zdup.narc'), $mainBytes) }
    $gpc1 = New-Gpc1 'inner.bin' ([Text.Encoding]::ASCII.GetBytes('GPC1memberdata16'))
    [IO.File]::WriteAllBytes((Join-Path $data 'sub\nested.gp1'), (New-PackedGp1 $gpc1))
    if ($ExtraArchive) {
        $extraBytes = New-Narc @('extra.bin') @([Text.Encoding]::ASCII.GetBytes($ExtraArchive))
        [IO.File]::WriteAllBytes((Join-Path $data 'extra.narc'), $extraBytes)
    }
}

function Invoke-Textures([string]$Build) {
    $script:lastLogs = New-Object 'System.Collections.Generic.List[string]'
    $log = [Action[string]]{ param($message) $script:lastLogs.Add([string]$message) }
    $result = [Dqix.Preparation.TextureStage]::Run($Build, $log, [Threading.CancellationToken]::None)
    return $result
}
function Get-StoreCounts {
    foreach ($line in $script:lastLogs) {
        if ($line -match 'Textures resource store: (\d+) processed, (\d+) reused') {
            return [pscustomobject]@{ Processed = [int]$Matches[1]; Reused = [int]$Matches[2] }
        }
    }
    throw 'Textures resource store log line was not written.'
}
function Get-Tree([string]$Folder) {
    $map = @{}
    if (!(Test-Path -LiteralPath $Folder)) { return $map }
    foreach ($dir in @(Get-ChildItem -LiteralPath $Folder -Directory -Recurse)) {
        $map[$dir.FullName.Substring($Folder.Length) + '\'] = 'dir'
    }
    foreach ($file in @(Get-ChildItem -LiteralPath $Folder -File -Recurse)) {
        $map[$file.FullName.Substring($Folder.Length)] = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
    }
    return $map
}
function Assert-SameTree($Left, $Right, [string]$Message) {
    $keys = @($Left.Keys)
    $same = ($Left.Count -eq $Right.Count)
    if ($same) { foreach ($key in $keys) { if (!$Right.ContainsKey($key) -or $Right[$key] -ne $Left[$key]) { $same = $false; break } } }
    if (!$same) {
        $missing = @($Left.Keys | Where-Object { !$Right.ContainsKey($_) })
        $extra = @($Right.Keys | Where-Object { !$Left.ContainsKey($_) })
        $diff = @($Left.Keys | Where-Object { $Right.ContainsKey($_) -and $Left[$_] -ne $Right[$_] })
        Write-Host ("Tree diff: missing=" + ($missing -join ',') + " extra=" + ($extra -join ',') + " changed=" + ($diff -join ','))
    }
    Assert $same $Message
}

$run = Join-Path $env:TEMP ('dqix-texture-wiring-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($run)
try {
    Use-Map @{}
    $buildA = Join-Path $run 'inc'
    [void][IO.Directory]::CreateDirectory($buildA)
    New-Fixture $buildA
    $rootCount = 6

    # ---- 1. Fresh full run -------------------------------------------------
    Invoke-Textures $buildA | Out-Null
    $firstTree = Get-Tree (Join-Path $buildA 'TEXTURE_EXPORT')
    $counts = Get-StoreCounts
    Assert ($counts.Processed -eq $rootCount) ("Fresh run processed " + $counts.Processed + " of " + $rootCount + " roots.")
    Assert ($counts.Reused -eq 0) 'Fresh run reused resources without a store.'
    $rows = @(Import-Csv -LiteralPath (Join-Path $buildA 'TEXTURE_EXPORT\files.csv'))
    Assert ($rows.Count -ge 10) ('Unexpected files.csv row count: ' + $rows.Count)
    $main = @($rows | Where-Object { $_.Source -ceq 'main.narc' })[0]
    Assert ($main.Status -ceq 'archive-extracted') 'main.narc was not extracted.'
    Assert (Test-Path -LiteralPath (Join-Path $buildA ('TEXTURE_EXPORT\assets\' + $main.Id + '\files\alpha.bin'))) 'main.narc member alpha.bin missing.'
    $dup = @($rows | Where-Object { $_.Source -ceq 'zdup.narc' })[0]
    Assert ($dup.Status -ceq 'duplicate-archive' -and $dup.CanonicalId -ceq $main.Id) 'Duplicate archive row or canonical id differs.'
    $packed = @($rows | Where-Object { $_.Source -ceq 'packed.nsbmd' })[0]
    Assert ($packed.Status -ceq 'compressed-expanded') 'LZ10 root was not expanded.'
    $packedChild = @($rows | Where-Object { $_.Source -like 'packed.nsbmd > decoded.nsbmd' })[0]
    Assert ($packedChild.Status -ceq 'nitro-input' -and $packedChild.Detail -ceq 'root:') 'LZ10 child nitro row differs.'
    $gp1 = @($rows | Where-Object { $_.Source -ceq 'sub\nested.gp1' })[0]
    Assert ($gp1.Status -ceq 'compressed-expanded') 'Packed GP1 root was not expanded.'
    $gp1Child = @($rows | Where-Object { $_.Source -like 'sub\nested.gp1 > decompressed.gpc1' })[0]
    Assert ($gp1Child.Status -ceq 'archive-extracted' -and $gp1Child.Detail -ceq '1 entries') 'Packed GP1 GPC1 child was not extracted.'
    $audio = @($rows | Where-Object { $_.Source -ceq 'song.sdat' })[0]
    Assert ($audio.Status -ceq 'audio-video') 'Audio row status differs.'
    $summary = Get-Content -LiteralPath (Join-Path $buildA 'TEXTURE_EXPORT\summary.json') -Raw | ConvertFrom-Json
    Assert ($summary.RootFiles -eq $rootCount -and $summary.DuplicateArchives -eq 1) 'Summary counts differ.'
    $cleanA = Join-Path $run 'clean1'
    [void][IO.Directory]::CreateDirectory($cleanA)
    New-Fixture $cleanA
    Invoke-Textures $cleanA | Out-Null
    Assert-SameTree $firstTree (Get-Tree (Join-Path $cleanA 'TEXTURE_EXPORT')) 'Fresh output differs from a clean full build.'

    # ---- 2. No change: zero processing ------------------------------------
    Remove-Item -LiteralPath (Join-Path $buildA 'TEXTURE_EXPORT') -Recurse -Force
    Invoke-Textures $buildA | Out-Null
    $counts = Get-StoreCounts
    Assert ($counts.Processed -eq 0 -and $counts.Reused -eq $rootCount) 'No-change run did not reuse every resource.'
    Assert-SameTree $firstTree (Get-Tree (Join-Path $buildA 'TEXTURE_EXPORT')) 'No-change output differs from the first run.'

    # ---- 3. Viewer-only change: zero processing ---------------------------
    $overrides = @{ 'DqixTextureViewer.cs' = (HashText 'viewer-edit') }
    Use-Map $overrides
    Remove-Item -LiteralPath (Join-Path $buildA 'TEXTURE_EXPORT') -Recurse -Force
    Invoke-Textures $buildA | Out-Null
    $counts = Get-StoreCounts
    Assert ($counts.Processed -eq 0) 'Viewer-only change processed resources.'
    Assert-SameTree $firstTree (Get-Tree (Join-Path $buildA 'TEXTURE_EXPORT')) 'Viewer-only output differs.'

    # ---- 4. Decoder change: every root processed --------------------------
    $decoderFile = [string]@($stageRow.Files)[0]
    Use-Map @{ $decoderFile = (HashText 'decoder-edit') }
    Remove-Item -LiteralPath (Join-Path $buildA 'TEXTURE_EXPORT') -Recurse -Force
    Invoke-Textures $buildA | Out-Null
    $counts = Get-StoreCounts
    Assert ($counts.Processed -eq $rootCount) 'Decoder change did not process every root.'
    Assert-SameTree $firstTree (Get-Tree (Join-Path $buildA 'TEXTURE_EXPORT')) 'Decoder-change output differs.'

    # ---- 4b. Archive decoder change: declared archive reader moves the textures decoder version ----
    $archiveDecoder = 'DqixArchiveExtraction.cs'
    Assert (@($stageRow.Files) -contains $archiveDecoder) 'Archive decoder is not a declared textures dependency.'
    Use-Map @{ $archiveDecoder = (HashText 'archive-decoder-edit') }
    Remove-Item -LiteralPath (Join-Path $buildA 'TEXTURE_EXPORT') -Recurse -Force
    Invoke-Textures $buildA | Out-Null
    $counts = Get-StoreCounts
    Assert ($counts.Processed -eq $rootCount) 'Archive decoder change did not process every textures-stage root.'
    Assert-SameTree $firstTree (Get-Tree (Join-Path $buildA 'TEXTURE_EXPORT')) 'Archive-decoder-change output differs.'

    # ---- 5. Processor change: every root processed ------------------------
    $processorFile = [string]@($stageRow.Bodies)[0]
    Use-Map @{ $processorFile = (HashText 'processor-edit') }
    Remove-Item -LiteralPath (Join-Path $buildA 'TEXTURE_EXPORT') -Recurse -Force
    Invoke-Textures $buildA | Out-Null
    $counts = Get-StoreCounts
    Assert ($counts.Processed -eq $rootCount) 'Processor change did not process every root.'
    Assert-SameTree $firstTree (Get-Tree (Join-Path $buildA 'TEXTURE_EXPORT')) 'Processor-change output differs.'

    # Restore the base versions so the store records the current versions again.
    Use-Map @{}
    Remove-Item -LiteralPath (Join-Path $buildA 'TEXTURE_EXPORT') -Recurse -Force
    Invoke-Textures $buildA | Out-Null
    $counts = Get-StoreCounts
    Assert ($counts.Processed -eq $rootCount) 'Restored versions did not process every root.'
    Assert-SameTree $firstTree (Get-Tree (Join-Path $buildA 'TEXTURE_EXPORT')) 'Restored-version output differs.'

    # ---- 6. One root file changed: only that root processed ---------------
    [IO.File]::WriteAllText((Join-Path $buildA 'UNPACKED\data\plain.bin'), 'hello plain v2')
    Remove-Item -LiteralPath (Join-Path $buildA 'TEXTURE_EXPORT') -Recurse -Force
    Invoke-Textures $buildA | Out-Null
    $counts = Get-StoreCounts
    Assert ($counts.Processed -eq 1 -and $counts.Reused -eq ($rootCount - 1)) 'One changed plain root processed the wrong resource set.'
    $clean2 = Join-Path $run 'clean2'
    [void][IO.Directory]::CreateDirectory($clean2)
    New-Fixture $clean2
    [IO.File]::WriteAllText((Join-Path $clean2 'UNPACKED\data\plain.bin'), 'hello plain v2')
    Invoke-Textures $clean2 | Out-Null
    Assert-SameTree (Get-Tree (Join-Path $buildA 'TEXTURE_EXPORT')) (Get-Tree (Join-Path $clean2 'TEXTURE_EXPORT')) 'One-root incremental output differs from clean full.'

    # ---- 7. One archive changed: only that root processed, duplicate flips -
    $newMain = New-Narc @('alpha.bin', 'beta.bin') @([Text.Encoding]::ASCII.GetBytes('alpha-v2'), [Text.Encoding]::ASCII.GetBytes('beta-data'))
    [IO.File]::WriteAllBytes((Join-Path $buildA 'UNPACKED\data\main.narc'), $newMain)
    Remove-Item -LiteralPath (Join-Path $buildA 'TEXTURE_EXPORT') -Recurse -Force
    Invoke-Textures $buildA | Out-Null
    $counts = Get-StoreCounts
    Assert ($counts.Processed -eq 1 -and $counts.Reused -eq ($rootCount - 1)) 'Changed archive processed the wrong resource set.'
    $rows = @(Import-Csv -LiteralPath (Join-Path $buildA 'TEXTURE_EXPORT\files.csv'))
    Assert (@($rows | Where-Object { $_.Source -ceq 'zdup.narc' })[0].Status -ceq 'archive-extracted') 'Cached duplicate root was not promoted to canonical.'
    $clean3 = Join-Path $run 'clean3'
    [void][IO.Directory]::CreateDirectory($clean3)
    New-Fixture $clean3
    [IO.File]::WriteAllText((Join-Path $clean3 'UNPACKED\data\plain.bin'), 'hello plain v2')
    [IO.File]::WriteAllBytes((Join-Path $clean3 'UNPACKED\data\main.narc'), $newMain)
    Invoke-Textures $clean3 | Out-Null
    Assert-SameTree (Get-Tree (Join-Path $buildA 'TEXTURE_EXPORT')) (Get-Tree (Join-Path $clean3 'TEXTURE_EXPORT')) 'Archive-change incremental output differs from clean full.'

    # ---- 8. New archive added: only the new root processed ----------------
    $extraBytes = New-Narc @('extra.bin') @([Text.Encoding]::ASCII.GetBytes('extra-data'))
    [IO.File]::WriteAllBytes((Join-Path $buildA 'UNPACKED\data\extra.narc'), $extraBytes)
    Remove-Item -LiteralPath (Join-Path $buildA 'TEXTURE_EXPORT') -Recurse -Force
    Invoke-Textures $buildA | Out-Null
    $counts = Get-StoreCounts
    Assert ($counts.Processed -eq 1 -and $counts.Reused -eq $rootCount) 'New archive processed the wrong resource set.'
    $clean4 = Join-Path $run 'clean4'
    [void][IO.Directory]::CreateDirectory($clean4)
    New-Fixture $clean4
    [IO.File]::WriteAllText((Join-Path $clean4 'UNPACKED\data\plain.bin'), 'hello plain v2')
    [IO.File]::WriteAllBytes((Join-Path $clean4 'UNPACKED\data\main.narc'), $newMain)
    [IO.File]::WriteAllBytes((Join-Path $clean4 'UNPACKED\data\extra.narc'), $extraBytes)
    Invoke-Textures $clean4 | Out-Null
    Assert-SameTree (Get-Tree (Join-Path $buildA 'TEXTURE_EXPORT')) (Get-Tree (Join-Path $clean4 'TEXTURE_EXPORT')) 'New-archive incremental output differs from clean full.'

    # ---- 9. Damaged store manifest: full rebuild equals clean full --------
    $manifestPath = Join-Path $buildA '.prepared-resources\textures\resource-manifest.json'
    Assert (Test-Path -LiteralPath $manifestPath -PathType Leaf) 'The resource store manifest was not written.'
    [IO.File]::WriteAllText($manifestPath, '{damaged manifest')
    Remove-Item -LiteralPath (Join-Path $buildA 'TEXTURE_EXPORT') -Recurse -Force
    Invoke-Textures $buildA | Out-Null
    $counts = Get-StoreCounts
    Assert ($counts.Processed -eq ($rootCount + 1)) 'Damaged manifest did not fall back to a full rebuild.'
    Assert-SameTree (Get-Tree (Join-Path $buildA 'TEXTURE_EXPORT')) (Get-Tree (Join-Path $clean4 'TEXTURE_EXPORT')) 'Damaged-manifest rebuild output differs from clean full.'
    $rebuilt = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
    Assert ($rebuilt.SchemaVersion -eq 1 -and $rebuilt.Kind -ceq 'dqix-resource-manifest') 'Resource manifest was not rebuilt.'

    # ---- 10. Store disabled: full rebuild equals clean full ---------------
    [Dqix.Preparation.DqixStageResourceSession]::ClearDependencyHashes()
    Remove-Item -LiteralPath (Join-Path $buildA '.prepared-resources') -Recurse -Force
    Remove-Item -LiteralPath (Join-Path $buildA 'TEXTURE_EXPORT') -Recurse -Force
    # With no ambient hashes the session finds the stage table in the repository root only when cwd
    # is the repository; run from the temp folder so no table is found and the store is disabled.
    $savedDirectory = [Environment]::CurrentDirectory
    [Environment]::CurrentDirectory = $run
    try { Invoke-Textures $buildA | Out-Null } finally { [Environment]::CurrentDirectory = $savedDirectory }
    Assert (@($script:lastLogs | Where-Object { $_ -like 'Textures resource store:*' }).Count -eq 0) 'Disabled store wrote a resource store log line.'
    Assert-SameTree (Get-Tree (Join-Path $buildA 'TEXTURE_EXPORT')) (Get-Tree (Join-Path $clean4 'TEXTURE_EXPORT')) 'Disabled-store output differs from clean full.'

    Write-Output "PASS: $checks texture stage resource wiring checks."
} finally {
    [Dqix.Preparation.DqixStageResourceSession]::ClearDependencyHashes()
    if (Test-Path -LiteralPath $run) { Remove-Item -LiteralPath $run -Recurse -Force -ErrorAction SilentlyContinue }
}
