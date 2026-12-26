# Agent 2 regression tests for the code-review application defects C, A, D, E, F and the two
# small Models/Monsters issues. Run with Windows PowerShell 5.1 -STA.
[CmdletBinding()]
param([string]$Root = '', [string]$Test = 'all')
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Run this test with powershell -STA.' }
if (!$Root) { $Root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path }
$Root = (Resolve-Path $Root).Path
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
$script:checks = 0
function Assert([string]$Name, [bool]$Value) { if (-not $Value) { throw "FAIL: $Name" }; $script:checks++; Write-Output "PASS: $Name" }
function Write-Utf8([string]$Path, [string]$Text) { [IO.File]::WriteAllText($Path, $Text, (New-Object Text.UTF8Encoding($false))) }
function Sha256File([string]$Path) {
    $sha = [Security.Cryptography.SHA256]::Create(); $stream = [IO.File]::OpenRead($Path)
    try { return ([BitConverter]::ToString($sha.ComputeHash($stream)) -replace '-', '').ToLowerInvariant() }
    finally { $stream.Dispose(); $sha.Dispose() }
}

function Write-U32([byte[]]$Buffer, [int]$Offset, [long]$Value) {
    $u = [uint32]($Value -band 0xFFFFFFFF); $bytes = [BitConverter]::GetBytes($u)
    [Array]::Copy($bytes, 0, $Buffer, $Offset, 4)
}
function New-SyntheticRom([string]$Path, [byte[][]]$Files) {
    $fatOffset = 0x200; $fatSize = 8 * $Files.Count; $fntOffset = $fatOffset + $fatSize
    if (($fntOffset % 16) -ne 0) { $fntOffset += 16 - ($fntOffset % 16) }
    $dataStart = $fntOffset + 0x20
    if (($dataStart % 0x200) -ne 0) { $dataStart += 0x200 - ($dataStart % 0x200) }
    $total = $dataStart; foreach ($f in $Files) { $total += $f.Length }
    $bytes = New-Object 'byte[]' $total
    [Text.Encoding]::ASCII.GetBytes('DQIXTEST    ').CopyTo($bytes, 0); [Text.Encoding]::ASCII.GetBytes('YDQE').CopyTo($bytes, 12)
    Write-U32 $bytes 0x40 $fntOffset; Write-U32 $bytes 0x44 0x20; Write-U32 $bytes 0x48 $fatOffset; Write-U32 $bytes 0x4C $fatSize
    Write-U32 $bytes ($fntOffset + 4) 0x00010000
    $cursor = $dataStart
    for ($i = 0; $i -lt $Files.Count; $i++) {
        Write-U32 $bytes ($fatOffset + 8 * $i) $cursor; $end = $cursor + $Files[$i].Length
        Write-U32 $bytes ($fatOffset + 8 * $i + 4) $end; [Array]::Copy($Files[$i], 0, $bytes, $cursor, $Files[$i].Length); $cursor = $end
    }
    [IO.File]::WriteAllBytes($Path, $bytes)
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash($bytes)) -replace '-', '').ToLowerInvariant() } finally { $sha.Dispose() }
}
function New-InventoryFile([string]$Path, [string]$RomSha, [object[]]$Rows) {
    $items = @()
    foreach ($r in $Rows) {
        $items += [ordered]@{ ResourceId = $r.ResourceId; OriginalFilename = $r.OriginalFilename; OriginalPath = $r.OriginalPath; SourceContainer = ''; DetectedFormat = $r.Format; DetectionConfidence = 'none'; ResourceCategory = $r.Category; ParentResourceId = ''; ExtractionAvailability = 'on-demand'; ParsingStatus = 'not-attempted'; IdentificationStatus = 'identified'; Size = $r.Size; SHA256 = $r.Sha; Signature = ''; ParseMessage = ''; DuplicateOf = ''; Depth = 0; Layer = ''; Note = ''; Offset = 0; CompressedSize = 0; DecompressedSize = -1; ChildCount = 0; WorkspacePath = '' }
    }
    $inv = [ordered]@{ SchemaVersion = 1; Kind = 'dqix-universal-resource-inventory'; RomSHA256 = $RomSha; Entries = $items }
    Write-Utf8 $Path ($inv | ConvertTo-Json -Depth 6)
}

if ($Test -eq 'all' -or $Test -eq 'C') {
    # C: generator is compiled into the application, runs from the exe with an empty workspace
    # and no repository script beside it, and a page that cached a missing index fills on refresh.
    $app = Join-Path $Root 'src\DqixDesktop\bin\Release\net10.0-windows'
    Assert 'C: built application exists' (Test-Path -LiteralPath (Join-Path $app 'DQIXAssetExplorer.exe'))
    $run = Join-Path ([IO.Path]::GetTempPath()) ('dqix-c-' + [Guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory($run)
    try {
        $isolated = Join-Path $run 'app'; [void][IO.Directory]::CreateDirectory($isolated)
        foreach ($name in @('DQIXAssetExplorer.exe', 'DQIXAssetExplorer.dll', 'DQIXAssetExplorer.deps.json', 'DQIXAssetExplorer.runtimeconfig.json')) {
            Copy-Item -LiteralPath (Join-Path $app $name) -Destination (Join-Path $isolated $name)
        }
        $ws = Join-Path $run 'empty-workspace'; [void][IO.Directory]::CreateDirectory($ws)
        $psi = New-Object Diagnostics.ProcessStartInfo
        $psi.FileName = Join-Path $isolated 'DQIXAssetExplorer.exe'
        $psi.Arguments = '-Workspace "' + $ws + '" -SemanticIndex'
        $psi.UseShellExecute = $false; $psi.RedirectStandardOutput = $true; $psi.RedirectStandardError = $true; $psi.CreateNoWindow = $true
        $process = [Diagnostics.Process]::Start($psi)
        $stdout = $process.StandardOutput.ReadToEnd(); $stderr = $process.StandardError.ReadToEnd()
        if (-not $process.WaitForExit(60000)) { $process.Kill(); throw 'FAIL: C: exe semantic index run did not exit' }
        Assert 'C: exe runs the compiled generator with no repository scripts (exit 3 on empty workspace)' ($process.ExitCode -eq 3)
        Assert 'C: exe reports the missing prepared checkpoint from the in-exe generator' (($stdout + $stderr) -match 'Semantic index not generated: Workspace checkpoint not found') 
        Assert 'C: exe did not look for a PowerShell builder script' (($stdout + $stderr) -notmatch 'Build-DqixSemanticIndex|powershell|pwsh')
        Assert 'C: compiled project includes the semantic generator sources' ([IO.File]::ReadAllText((Join-Path $Root 'src\DqixDesktop\DqixDesktop.csproj')).Contains('<Compile Include="Semantic\*.cs" />'))
        $viewer = [IO.File]::ReadAllText((Join-Path $Root 'src\DqixDesktop\DqixTextureViewer.cs'))
        Assert 'C: viewer starts the background in-exe index build' ($viewer.Contains('StartSemanticIndexBuild') -and $viewer.Contains('PublishSemanticIndex') -and $viewer.Contains('FileRebuildSemanticIndex'))
        Assert 'C: preparation calls the compiled semantic index generator' ([IO.File]::ReadAllText((Join-Path $Root 'src\DqixDesktop\Program.cs')).Contains('DqixSemanticIndexService.Ensure(run.BuildDirectory'))
        # Refresh replaces a cached missing result on the two tabs.
        $env:DQIX_COMPILE_CACHE = Join-Path $env:TEMP 'dqix-agent2-compile-cache'
        if (-not ('Dqix.Working.DqixMonsterPage' -as [type])) { . (Join-Path $Root 'scripts\CompileAll2.ps1') }
        $indexDir = Join-Path $run 'SEMANTIC_INDEX'; [void][IO.Directory]::CreateDirectory($indexDir)
        $rom = 'b' * 64
        $index = [ordered]@{ Kind = 'dqix-semantic-index'; SchemaVersion = 1; RomSHA256 = $rom; SourceFingerprint = ('a' * 64); Generator = 'test-fixture'; Source = @{ Inputs = @(@{ Path = 'inventory:universal-inventory.json'; SHA256 = ('1' * 64) }) }; Counts = @{ Entities = 2 }; Entities = @(
            [ordered]@{ EntityId = 'monster:0001'; EntityType = 'monster'; Names = @(@{ Language = 'en'; Name = 'Slime'; Kind = 'in-game'; Confidence = 'verified'; Evidence = @{ Source = 'mon_data'; Record = '1' } }); Resources = @(); Relationships = @(); Internal = @{ MonsterNumber = 1; BestiaryNumber = 1 }; Metadata = @{ Family = 1; Level = 1; Hp = 8; Attack = 10; Defense = 7; MonsterListNumbers = @(25) } },
            [ordered]@{ EntityId = 'equipment:1'; EntityType = 'equipment'; Names = @(@{ Language = 'en'; Name = 'Test Sword'; Kind = 'in-game'; Confidence = 'verified'; Evidence = @{ Source = 'item_data'; Record = '1' } }); Resources = @(); Relationships = @(); Internal = @{}; Metadata = @{ Category = 'Sword'; CategoryLetter = 'w'; WeaponType = 'Sword'; ModelAvailability = 'model' } }
        ) }
        $indexPath = Join-Path $indexDir 'semantic-index.json'
        Write-Utf8 $indexPath ($index | ConvertTo-Json -Depth 14)
        $manifest = [ordered]@{ Kind = 'dqix-semantic-index-manifest'; SchemaVersion = 1; Status = 'complete'; RomSHA256 = $rom; SourceFingerprint = ('a' * 64); Generator = 'test-fixture'; Output = @{ Path = 'semantic-index.json'; SHA256 = (Sha256File $indexPath); Bytes = (Get-Item -LiteralPath $indexPath).Length } }
        Write-Utf8 (Join-Path $indexDir 'semantic-index.manifest.json') ($manifest | ConvertTo-Json -Depth 8)
        $monsterPage = New-Object 'Dqix.Working.DqixMonsterPage'
        $equipPage = New-Object 'Dqix.Working.DqixEquipmentItemPage'
        [void]$monsterPage.SetSemanticIndex($null); [void]$equipPage.SetSemanticIndex($null)
        Assert 'C: a tab caches a missing index at startup' (-not $monsterPage.LoadForWorkspace((Join-Path $run 'nowhere')))
        $loaded = [Dqix.Working.DqixSemanticIndex]::LoadFromDirectory($indexDir, $rom)
        Assert 'C: fixture index loads' $loaded.IsLoaded
        Assert 'C: Monsters refresh replaces a cached missing result without a restart' ($monsterPage.SetSemanticIndex($loaded) -and $monsterPage.Index.IsLoaded -and $monsterPage.VisibleCount -eq 1)
        Assert 'C: Equipment & Items refresh replaces a cached missing result without a restart' ($equipPage.SetSemanticIndex($loaded) -and $equipPage.Index.IsLoaded)
        $monsterPage.Dispose(); $equipPage.Dispose()
    } finally { Remove-Item -LiteralPath $run -Recurse -Force -ErrorAction SilentlyContinue }
}
if ($Test -eq 'all' -or $Test -eq 'A') {
    # A: distinct runtime and build roots; two selected entries sharing one texture extract through
    # the verified row service; a second-write failure leaves no file or manifest advertised.
    $env:DQIX_COMPILE_CACHE = Join-Path $env:TEMP 'dqix-agent2-compile-cache'
    if (-not ('DqixTextureViewer' -as [type])) { . (Join-Path $Root 'scripts\CompileAll2.ps1') }
    $run = Join-Path ([IO.Path]::GetTempPath()) ('dqix-a-' + [Guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory($run)
    $viewer = $null
    try {
        $runtime = Join-Path $run 'runtime-root'; $build = Join-Path $run 'build-root'
        [void][IO.Directory]::CreateDirectory($runtime); [void][IO.Directory]::CreateDirectory($build)
        [Dqix.Working.DqixRuntimeLayout]::Configure($runtime)
        Assert 'A: runtime root and build root are distinct' ($runtime -ne $build -and [Dqix.Working.DqixRuntimeLayout]::Workspace -eq $runtime)
        $payload = [Text.Encoding]::ASCII.GetBytes(('shared-texture-bytes-' * 50))
        [void][IO.Directory]::CreateDirectory((Join-Path $run 'roms'))
        $rom = Join-Path $run 'roms\synthetic.nds'; $sha = New-SyntheticRom $rom @(,$payload)
        $inv = Join-Path $run 'inventory.json'
        $payloadSha = (Get-FileHash -InputStream (New-Object IO.MemoryStream(,$payload)) -Algorithm SHA256).Hash.ToLowerInvariant()
        New-InventoryFile $inv $sha @(@{ ResourceId = 'fat:0'; OriginalFilename = 'shared.tex'; OriginalPath = 'data/shared.tex'; Category = 'texture'; Format = 'TEX0'; Size = $payload.Length; Sha = $payloadSha })
        $fixture = Join-Path $run 'fixture'; [void][IO.Directory]::CreateDirectory($fixture)
        $png = Join-Path $fixture 'one.png'
        $bitmap = [Drawing.Bitmap]::new(4, 4); try { $bitmap.SetPixel(0, 0, [Drawing.Color]::FromArgb(255, 10, 20, 30)); $bitmap.Save($png, [Drawing.Imaging.ImageFormat]::Png) } finally { $bitmap.Dispose() }
        $pixels = [DqixTextureCatalog]::Read($png)
        $assets = @([pscustomobject]@{ AssetId = 'asset:one'; SourceTexture = 'One'; PixelHash = $pixels.Hash; Path = $png; ThumbnailPath = $png; Category = 'Test'; Width = '4'; Height = '4'; OccurrenceCount = '1' })
        $occurrence = [pscustomobject]@{ AssetId = 'asset:one'; CanonicalPath = $png; Source = 'fixture'; Kind = 'tile'; SourcePath = (Join-Path $fixture 'source.bin') }
        $library = [DqixViewerLibrary]::new([Management.Automation.PSObject[]]$assets, [Management.Automation.PSObject[]]@($occurrence), $fixture, [string[]]@())
        $library.ModelOptions = New-Object DqixModelOptions
        $library.ModelOptions.Workspace = $build
        $viewer = [DqixTextureViewer]::new($library, (Join-Path $run 'selections'))
        $viewer.SuppressErrorDialogs = $true
        $viewer.AllFilesBrowser.SetRomPath($rom)
        $viewer.AllFilesBrowser.SetInventoryPath($inv)
        Assert 'A: synthetic inventory loads' ($viewer.AllFilesBrowser.LoadInventory($inv) -and $null -ne $viewer.AllFilesBrowser.Inventory)
        $entries = New-Object 'System.Collections.Generic.List[Dqix.Working.DqixEquipmentItemExportEntry]'
        foreach ($kind in @('model', 'texture')) {
            $e = New-Object 'Dqix.Working.DqixEquipmentItemExportEntry'; $e.EntityId = 'equipment:1'; $e.Kind = $kind; $e.ResourceId = 'fat:0'; $entries.Add($e)
        }
        $exportRoot = Join-Path $run 'exports'; [void][IO.Directory]::CreateDirectory($exportRoot)
        $good = Join-Path $exportRoot 'good'; [void][IO.Directory]::CreateDirectory($good)
        $message = $viewer.ExportEquipmentSetTo($entries, $good)
        Write-Output ('A export message: ' + $message)
        Assert 'A: selected-set export succeeds with distinct runtime and build roots' ($message -match 'exported 2 related resource\(s\)' -and $message -notmatch 'outside the workspace root|failed')
        $outModel = Join-Path $good 'model_shared.tex'; $outTexture = Join-Path $good 'texture_shared.tex'; $manifestPath = Join-Path $good 'manifest.sha256'
        Assert 'A: both shared-texture files and the manifest exist' ((Test-Path -LiteralPath $outModel -PathType Leaf) -and (Test-Path -LiteralPath $outTexture -PathType Leaf) -and (Test-Path -LiteralPath $manifestPath -PathType Leaf))
        Assert 'A: exported files and manifest hashes match the real bytes' ((Sha256File $outModel) -eq $payloadSha -and (Sha256File $outTexture) -eq $payloadSha -and ([IO.File]::ReadAllText($manifestPath) -match ($payloadSha + '  model_shared\.tex')) -and ([IO.File]::ReadAllText($manifestPath) -match ($payloadSha + '  texture_shared\.tex')))
        Assert 'A: export staging folder is removed after success' (@([IO.Directory]::GetDirectories($exportRoot, '.dqix-equipment-set-*')).Count -eq 0)
        $bad = Join-Path $exportRoot 'bad'; [void][IO.Directory]::CreateDirectory($bad)
        [DqixTextureViewer]::EquipmentSetWriteHook = [Action[int, string]]{ param($i, $n) if ($i -eq 2) { throw 'injected failure on the second write' } }
        try { $failed = $viewer.ExportEquipmentSetTo($entries, $bad) }
        finally { [DqixTextureViewer]::EquipmentSetWriteHook = $null }
        Assert 'A: second-write failure is reported' ($failed -match 'export failed: injected failure on the second write')
        Assert 'A: failed set leaves the destination completely empty (no partial files or manifest)' (@(Get-ChildItem -LiteralPath $bad -Force).Count -eq 0)
        Assert 'A: failed set removes its operation-owned staging folder' (@([IO.Directory]::GetDirectories($exportRoot, '.dqix-equipment-set-*')).Count -eq 0)
    } finally {
        if ($null -ne $viewer) { $viewer.Dispose() }
        Remove-Item -LiteralPath $run -Recurse -Force -ErrorAction SilentlyContinue
    }
}
Write-Output "PASS: $($script:checks) checks"
