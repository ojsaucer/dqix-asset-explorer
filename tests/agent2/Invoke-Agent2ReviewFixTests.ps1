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
if ($Test -eq 'all' -or $Test -eq 'D') {
    # D: block the async scan until startup asks for the member index; prove no empty cache is
    # saved, then release one known package and prove its member appears on cold and warm starts.
    Add-Type -TypeDefinition @"
using System; using System.Threading;
public static class Agent2ScanGate {
    public static readonly ManualResetEvent Entered = new ManualResetEvent(false);
    public static readonly ManualResetEvent Release = new ManualResetEvent(false);
    public static readonly Action<string> Hook = delegate(string root) { Entered.Set(); Release.WaitOne(15000); };
}
"@
    $run = Join-Path ([IO.Path]::GetTempPath()) ('dqix-d-' + [Guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory($run)
    $env:DQIX_COMPILE_CACHE = Join-Path $run 'compile-cache'
    if (-not ('DqixAllFilesBrowser' -as [type])) { . (Join-Path $Root 'scripts\CompileAll2.ps1') }
    $form = $null; $form2 = $null
    try {
        $ws = Join-Path $run 'workspace'; [void][IO.Directory]::CreateDirectory($ws)
        Write-Utf8 (Join-Path $ws 'preparation-identity.json') ('{"RomSHA256":"' + ('c' * 64) + '","DataFingerprint":"' + ('d' * 64) + '","Build":"b-test"}')
        [IO.File]::WriteAllBytes((Join-Path $ws 'pack.gp2'), [byte[]](1, 2, 3, 4))
        $cache = [DqixMemberIndex]::CachePath($ws)
        Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
public static class Agent2MemberReader {
    public static int Calls;
    public static List<DqixArchiveMemberView> Read(string path) {
        Calls++;
        List<DqixArchiveMemberView> list = new List<DqixArchiveMemberView>();
        DqixArchiveMemberView m = new DqixArchiveMemberView();
        m.Path = "inside.tex"; m.Description = "fixture member"; m.Data = new byte[] { 9, 8, 7 };
        list.Add(m);
        return list;
    }
    public static readonly Func<string, List<DqixArchiveMemberView>> Reader = Read;
}
"@ -ReferencedAssemblies @([DqixAllFilesBrowser].Assembly.Location)
        $script:dReaderCallsBox = [Agent2MemberReader]
        $reader = [Agent2MemberReader]::Reader
        function PumpD([scriptblock]$Ready, [string]$What, [int]$Seconds = 15) {
            $clock = [Diagnostics.Stopwatch]::StartNew()
            do {
                [Windows.Forms.Application]::DoEvents()
                if (& $Ready) { return }
                if ($clock.Elapsed.TotalSeconds -gt $Seconds) { throw ('Timed out: ' + $What + '; status=' + $script:dBrowserStatus + '; loader=' + $script:dBrowser.Loader.Status + '; fail=' + $script:dBrowser.Loader.Failure + '; count=' + $script:dBrowser.CatalogCount + '; members=' + $script:dBrowser.MemberIndexCount) }
                Start-Sleep -Milliseconds 20
            } while ($true)
        }
        [DqixCatalogLoad]::BuildHook = [Agent2ScanGate]::Hook
        $browser = New-Object 'DqixAllFilesBrowser'
        $browser.Width = 900; $browser.Height = 600
        $browser.MemberIndexReader = [Agent2MemberReader]::Reader
        $form = New-Object Windows.Forms.Form
        $form.ShowInTaskbar = $false; $form.StartPosition = [Windows.Forms.FormStartPosition]::Manual
        $form.Location = New-Object Drawing.Point(-10000, -10000); $form.Size = New-Object Drawing.Size(950, 650)
        $form.Controls.Add($browser); $form.Show(); [Windows.Forms.Application]::DoEvents()
        $script:dBrowser = $browser
        $browser.LoadFromRootAsync($ws)
        Assert 'D: scan reached the blocked gate' ([Agent2ScanGate]::Entered.WaitOne(5000))
        $browser.LoadMemberIndex($ws)
        $script:dBrowserStatus = $browser.MemberIndexStatus
        Assert 'D: index request waits for the catalog scan instead of reading zero packages' ($browser.MemberIndexStatus -match 'waiting for the catalog scan' -and -not $browser.MemberIndexBuilding -and $browser.MemberIndexCount -eq 0)
        Assert ('D: pending root stored: ' + $browser.MemberIndexPendingRoot) ($browser.MemberIndexPendingRoot -eq $ws)
        Assert 'D: no empty member cache is saved while the scan is still blocked' (-not (Test-Path -LiteralPath $cache))
        [void][Agent2ScanGate]::Release.Set()
        PumpD { -not $browser.LoadIsBusy -and $browser.CatalogCount -gt 0 -and $browser.MemberIndexCount -eq 1 } 'cold scan and member index'
        Assert 'D: released package produces its member on a cold start' ($browser.MemberIndexCount -eq 1 -and @($browser.MemberIndexSnapshot() | Where-Object { $_.PackageRelative -eq 'pack.gp2' -and $_.MemberPath -eq 'inside.tex' }).Count -eq 1 -and [Agent2MemberReader]::Calls -eq 1)
        Assert 'D: cold build saved a one-package member cache' ((Test-Path -LiteralPath $cache -PathType Leaf) -and ([IO.File]::ReadAllLines($cache)[0] -match '\t1\t1\t0$'))
        [DqixCatalogLoad]::BuildHook = $null
        # Warm start: a second browser sees the same package and member from the saved cache.
        [Agent2MemberReader]::Calls = 0
        $browser2 = New-Object 'DqixAllFilesBrowser'
        $browser2.Width = 900; $browser2.Height = 600
        $browser2.MemberIndexReader = [Agent2MemberReader]::Reader
        $form2 = New-Object Windows.Forms.Form
        $form2.ShowInTaskbar = $false; $form2.StartPosition = [Windows.Forms.FormStartPosition]::Manual
        $form2.Location = New-Object Drawing.Point(-10000, -10000); $form2.Size = New-Object Drawing.Size(950, 650)
        $form2.Controls.Add($browser2); $form2.Show(); [Windows.Forms.Application]::DoEvents()
        $browser2.LoadFromRootAsync($ws)
        $browser2.LoadMemberIndex($ws)
        PumpD { -not $browser2.LoadIsBusy -and $browser2.CatalogCount -gt 0 -and $browser2.MemberIndexCount -eq 1 } 'warm scan and cached member index'
        Assert 'D: warm start shows the member from cache without rereading the package' ($browser2.MemberIndexCount -eq 1 -and $browser2.MemberIndexStatus -match 'read from the cache' -and [Agent2MemberReader]::Calls -eq 0)
    } finally {
        [DqixCatalogLoad]::BuildHook = $null
        if ($null -ne $form) { $form.Close(); $form.Dispose() }
        if ($null -ne $form2) { $form2.Close(); $form2.Dispose() }
        Remove-Item -LiteralPath $run -Recurse -Force -ErrorAction SilentlyContinue
    }
}

if ($Test -eq 'all' -or $Test -eq 'E') {
    # E: map export is awaited on a worker task with a real token while a UI timer keeps ticking,
    # duplicate actions are disabled, and in-app preparation passes -NoOpen and awaits the child
    # without blocking the viewer.
    $run = Join-Path ([IO.Path]::GetTempPath()) ('dqix-e-' + [Guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory($run)
    $env:DQIX_COMPILE_CACHE = Join-Path $run 'compile-cache'
    if (-not ('DqixMapViewPanel' -as [type])) { . (Join-Path $Root 'scripts\CompileAll2.ps1') }
    Add-Type -TypeDefinition @"
using System;
using System.Threading;
using System.Threading.Tasks;
public static class Agent2ExportGate {
    public static int Calls;
    public static bool SawCancellableToken;
    public static readonly Func<string, string, CancellationToken, Task<DqixMapGeometryExport.Result>> Action = Held;
    public static Task<DqixMapGeometryExport.Result> Held(string mapId, string folder, CancellationToken token) {
        Interlocked.Increment(ref Calls);
        SawCancellableToken = token.CanBeCanceled;
        return Task.Run(delegate {
            for (int i = 0; i < 20; i++) { token.ThrowIfCancellationRequested(); Thread.Sleep(100); }
            DqixMapGeometryExport.Result r = new DqixMapGeometryExport.Result();
            r.MapId = mapId; r.Directory = folder; r.ModelPath = "model.obj"; r.ModelMtlPath = "model.mtl";
            r.CollisionPath = "collision.json"; r.ReportPath = "report.json"; r.ImageCount = 1;
            return r;
        }, token);
    }
}
"@ -ReferencedAssemblies @([DqixMapViewPanel].Assembly.Location)
    $mapForm = $null; $viewer = $null
    try {
        $panel = [DqixMapViewPanel]::new($null, $null)
        $panel.Dock = [Windows.Forms.DockStyle]::Fill
        [DqixMapViewPanel].GetField('area', [Reflection.BindingFlags]'Instance,NonPublic').SetValue($panel, 'area_001')
        $panel.GeometryTaskAction = [Agent2ExportGate]::Action
        $mapForm = New-Object Windows.Forms.Form
        $mapForm.ShowInTaskbar = $false; $mapForm.StartPosition = [Windows.Forms.FormStartPosition]::Manual
        $mapForm.Location = New-Object Drawing.Point(-10000, -10000); $mapForm.Size = New-Object Drawing.Size(900, 600)
        $mapForm.Controls.Add($panel); $mapForm.Show(); [Windows.Forms.Application]::DoEvents()
        $ticks = 0
        $timer = New-Object Windows.Forms.Timer; $timer.Interval = 40
        $timer.Add_Tick([EventHandler]{ $script:eTicks++ })
        $script:eTicks = 0
        $timer.Start()
        [Agent2ExportGate]::Calls = 0
        $dest = Join-Path $run 'map-out'; [void][IO.Directory]::CreateDirectory($dest)
        $task = $panel.ExportGeometryToAsync($dest)
        $geoButton = $panel.Controls.Find('ExportMapGeometry', $true)[0]
        $sceneButton2 = $panel.Controls.Find('ExportMapScene', $true)[0]
        Assert 'E: export is in progress and disables duplicate export buttons' ($panel.ExportInProgress -and -not $geoButton.Enabled -and -not $sceneButton2.Enabled)
        $dupMessage = ''
        try { $second = $panel.ExportGeometryToAsync($dest); try { [void]$second.GetAwaiter().GetResult() } catch { $dupMessage = $_.Exception.InnerException.Message } } catch { $dupMessage = $_.Exception.Message }
        Assert 'E: second export while running is refused' ($dupMessage -match 'already running')
        $sw = [Diagnostics.Stopwatch]::StartNew()
        while (-not $task.IsCompleted -and $sw.Elapsed.TotalSeconds -lt 10) {
            [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 10
        }
        $timer.Stop(); $timer.Dispose()
        Assert 'E: held two-second map export finished' ($task.Status -eq [Threading.Tasks.TaskStatus]::RanToCompletion -and [Agent2ExportGate]::Calls -eq 1)
        Assert 'E: map export received a real cancellable token' ([Agent2ExportGate]::SawCancellableToken)
        Assert 'E: UI timer kept ticking during the held map export' ($script:eTicks -ge 10)
        Assert 'E: export status reports the written model and buttons re-enable' ($panel.StatusLine -match 'Exported model\.obj' -and -not $panel.ExportInProgress)

        # Preparation child: show the viewer, hold a fake child for over a second, pump DoEvents and
        # prove the timer keeps ticking, the child receives -NoOpen, and the one viewer stays usable.
        $fixture = Join-Path $run 'fixture'; [void][IO.Directory]::CreateDirectory($fixture)
        $png = Join-Path $fixture 'one.png'
        $bitmap = [Drawing.Bitmap]::new(4, 4); try { $bitmap.SetPixel(0, 0, [Drawing.Color]::FromArgb(255, 10, 20, 30)); $bitmap.Save($png, [Drawing.Imaging.ImageFormat]::Png) } finally { $bitmap.Dispose() }
        $pixels = [DqixTextureCatalog]::Read($png)
        $assets = @([pscustomobject]@{ AssetId = 'asset:one'; SourceTexture = 'One'; PixelHash = $pixels.Hash; Path = $png; ThumbnailPath = $png; Category = 'Test'; Width = '4'; Height = '4'; OccurrenceCount = '1' })
        $occurrence = [pscustomobject]@{ AssetId = 'asset:one'; CanonicalPath = $png; Source = 'fixture'; Kind = 'tile'; SourcePath = (Join-Path $fixture 'source.bin') }
        $library = [DqixViewerLibrary]::new([Management.Automation.PSObject[]]$assets, [Management.Automation.PSObject[]]@($occurrence), $fixture, [string[]]@())
        $library.ModelOptions = New-Object DqixModelOptions
        $library.ModelOptions.Workspace = $run
        $viewer = [DqixTextureViewer]::new($library, (Join-Path $run 'selections'))
        $viewer.SuppressErrorDialogs = $true
        $viewer.ShowInTaskbar = $false; $viewer.StartPosition = [Windows.Forms.FormStartPosition]::Manual
        $viewer.Location = New-Object Drawing.Point(-10000, -10000); $viewer.Size = New-Object Drawing.Size(1100, 700)
        $viewer.Show(); [Windows.Forms.Application]::DoEvents()
        $script:eSeenArguments = ''
        $script:eHookCalls = 0
        [DqixTextureViewer]::PreparationStartHook = [Func[Diagnostics.ProcessStartInfo, Diagnostics.Process]]{
            param($startInfo)
            $script:eSeenArguments = $startInfo.Arguments
            $script:eHookCalls++
            $fake = New-Object Diagnostics.ProcessStartInfo
            $fake.FileName = (Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe')
            $fake.Arguments = '-NoProfile -Command "Start-Sleep -Milliseconds 1200; exit 0"'
            $fake.UseShellExecute = $false; $fake.CreateNoWindow = $true
            return [Diagnostics.Process]::Start($fake)
        }
        $script:eTicks2 = 0
        $timer2 = New-Object Windows.Forms.Timer; $timer2.Interval = 40
        $timer2.Add_Tick([EventHandler]{ $script:eTicks2++ })
        $timer2.Start()
        $prep = $viewer.RunPreparationAsync('fixture.nds', $run)
        $sw2 = [Diagnostics.Stopwatch]::StartNew()
        while (-not $prep.IsCompleted -and $sw2.Elapsed.TotalSeconds -lt 10) {
            [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 10
        }
        $timer2.Stop(); $timer2.Dispose()
        try { [void]$prep.GetAwaiter().GetResult() } catch { throw ('FAIL: E preparation task: ' + $_.Exception.Message) }
        [DqixTextureViewer]::PreparationStartHook = $null
        Assert 'E: preparation child command line includes -Prepare, -Workspace and -NoOpen' ($script:eSeenArguments -match '-Prepare "fixture\.nds" -Workspace "' -and $script:eSeenArguments -match '-NoOpen')
        Assert 'E: preparation parent kept its UI timer ticking while the child ran' ($script:eTicks2 -ge 10)
        Assert 'E: preparation status reports a successful child without spawning another viewer' ($viewer.StatusText -match 'Prepared the workspace' -and $script:eHookCalls -eq 1 -and $viewer.Visible -and -not $viewer.IsDisposed)
    } finally {
        [DqixTextureViewer]::PreparationStartHook = $null
        if ($null -ne $mapForm) { $mapForm.Close(); $mapForm.Dispose() }
        if ($null -ne $viewer) { $viewer.Close(); $viewer.Dispose() }
        Remove-Item -LiteralPath $run -Recurse -Force -ErrorAction SilentlyContinue
    }
}

if ($Test -eq 'all' -or $Test -eq 'F') {
    # F: the converted exporter never removes a folder the user chose; ownership is recorded and
    # both batch paths share one publication routine. Cancel before the first write and inject a
    # failure just before the final move.
    $run = Join-Path ([IO.Path]::GetTempPath()) ('dqix-f-' + [Guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory($run)
    $env:DQIX_COMPILE_CACHE = Join-Path $run 'compile-cache'
    if (-not ('DqixCovGapExports' -as [type])) { . (Join-Path $Root 'scripts\CompileAll2.ps1') }
    $page = $null; $form = $null
    try {
        $bytes = New-Object 'byte[]' 64
        for ($i = 0; $i -lt 64; $i++) { $bytes[$i] = [byte]$i }
        # Single exporter: existing empty user folder survives a failure injected before the move.
        $existingSingle = Join-Path $run 'existing-single'; [void][IO.Directory]::CreateDirectory($existingSingle)
        [DqixCovGapExports]::PublishBeforeMoveHook = [Action[string]]{ param($folder) throw 'injected failure before final move' }
        try { $failedSingle = [DqixCovGapExports]::ExportConvertedRow('fat:0', 'data/member.bin', 'code', 'CODE', 'member.bin', $bytes, $null, $existingSingle, [Threading.CancellationToken]::None) }
        finally { [DqixCovGapExports]::PublishBeforeMoveHook = $null }
        Assert 'F: failure injected before the single export move is reported' ($failedSingle.Status -eq 'refused' -and $failedSingle.Message -match 'injected failure before final move')
        Assert 'F: existing empty folder survives the failed single export and stays empty' ((Test-Path -LiteralPath $existingSingle -PathType Container) -and @(Get-ChildItem -LiteralPath $existingSingle -Force).Count -eq 0)
        Assert 'F: failed single export removes its operation-owned partial folder' (@(Get-ChildItem -LiteralPath $run -Force -Directory | Where-Object { $_.Name -like 'existing-single.dqix-partial-*' }).Count -eq 0)
        # Success into an existing empty folder publishes files into that same folder.
        $goodSingle = Join-Path $run 'existing-good'; [void][IO.Directory]::CreateDirectory($goodSingle)
        $good = [DqixCovGapExports]::ExportConvertedRow('fat:0', 'data/member.bin', 'code', 'CODE', 'member.bin', $bytes, $null, $goodSingle, [Threading.CancellationToken]::None)
        Assert 'F: existing empty folder receives a complete single export without deletion' ($good.Status -eq 'pass' -and (Test-Path -LiteralPath (Join-Path $goodSingle 'provenance.json') -PathType Leaf) -and @(Get-ChildItem -LiteralPath $goodSingle -Force -File).Count -ge 2)

        # Synthetic ROM for batch tests.
        [void][IO.Directory]::CreateDirectory((Join-Path $run 'roms'))
        $rom = Join-Path $run 'roms\f.nds'; $sha = New-SyntheticRom $rom @(,$bytes)
        $inv = Join-Path $run 'inventory.json'
        New-InventoryFile $inv $sha @(@{ ResourceId = 'fat:0'; OriginalFilename = 'member.bin'; OriginalPath = 'data/member.bin'; Category = 'code'; Format = 'CODE'; Size = 64; Sha = $sha })
        $page = New-Object 'Dqix.Working.AllFilesPage'
        $form = New-Object Windows.Forms.Form
        $form.ShowInTaskbar = $false; $form.StartPosition = [Windows.Forms.FormStartPosition]::Manual
        $form.Location = New-Object Drawing.Point(-10000, -10000); $form.Size = New-Object Drawing.Size(900, 600)
        $form.Controls.Add($page); $form.Show(); [Windows.Forms.Application]::DoEvents()
        $page.SetInventoryPath($inv)
        [void]$page.LoadInventory($inv)
        $page.SetRomPath($rom)
        [void]$page.SelectRowById('fat:0')
        $row = $page.CurrentRow

        $rowList = New-Object 'System.Collections.Generic.List[Dqix.Working.DqixInventoryRow]'; $rowList.Add($row)
        $cts = New-Object Threading.CancellationTokenSource; $cts.Cancel()
        $existingBatch = Join-Path $run 'existing-batch'; [void][IO.Directory]::CreateDirectory($existingBatch)
        $cancelExisting = $page.ExportConvertedBatch($rowList, $existingBatch, $cts.Token, [Action[int,int]]$null)
        Assert 'F: synchronous batch cancelled before the first write reports cancellation with no writes' ($cancelExisting.Cancelled -and $cancelExisting.Written -eq 0)
        Assert 'F: cancelled synchronous batch keeps the selected existing empty folder and removes its manifest' ((Test-Path -LiteralPath $existingBatch -PathType Container) -and @(Get-ChildItem -LiteralPath $existingBatch -Force).Count -eq 0)

        $createdBatch = Join-Path $run 'created-batch'
        $cancelCreated = $page.ExportConvertedBatch($rowList, $createdBatch, $cts.Token, [Action[int,int]]$null)
        Assert 'F: cancelled synchronous batch removes the destination folder it created' ($cancelCreated.Cancelled -and -not (Test-Path -LiteralPath $createdBatch))

        # Failure injected just before a row folder move in the shared batch routine.
        $existingFailBatch = Join-Path $run 'existing-fail-batch'; [void][IO.Directory]::CreateDirectory($existingFailBatch)
        [DqixCovGapExports]::PublishBeforeMoveHook = [Action[string]]{ param($folder) throw 'injected batch move failure' }
        try { $failBatch = $page.ExportConvertedBatch($rowList, $existingFailBatch, [Threading.CancellationToken]::None, [Action[int,int]]$null) }
        finally { [DqixCovGapExports]::PublishBeforeMoveHook = $null }
        Assert 'F: batch move failure is reported with zero written rows' ($failBatch.Written -eq 0 -and $failBatch.Failures.Count -ge 1 -and $failBatch.Failures[0] -match 'injected batch move failure')
        Assert 'F: batch move failure leaves the existing empty folder empty and no manifest' ((Test-Path -LiteralPath $existingFailBatch -PathType Container) -and @(Get-ChildItem -LiteralPath $existingFailBatch -Force).Count -eq 0)
        Assert 'F: both batch paths call one shared publication routine' ([IO.File]::ReadAllText((Join-Path $Root 'src\DqixDesktop\Shell\AllFilesPage.cs')).Contains('RunConvertedBatch(session, list, destinationFolder') -and [IO.File]::ReadAllText((Join-Path $Root 'src\DqixDesktop\Shell\AllFilesPage.cs')).Contains('RunConvertedBatch(session, list, destination'))
    } finally {
        [DqixCovGapExports]::PublishBeforeMoveHook = $null
        if ($null -ne $form) { $form.Close(); $form.Dispose() }
        Remove-Item -LiteralPath $run -Recurse -Force -ErrorAction SilentlyContinue
    }
}

if ($Test -eq 'all' -or $Test -eq 'S' -or $Test -eq 'S1') {
    # S1: Models zero-match message with a clear-search action, and shared search visibility on
    # the Monsters/Equipment inspector tabs with the Models query retained on return.
    $run = Join-Path ([IO.Path]::GetTempPath()) ('dqix-s1-' + [Guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory($run)
    $env:DQIX_COMPILE_CACHE = Join-Path $run 'compile-cache'
    if (-not ('DqixModelBrowser' -as [type])) { . (Join-Path $Root 'scripts\CompileAll2.ps1') }
    $viewer = $null
    try {
        $fixture = Join-Path $run 'fixture'; [void][IO.Directory]::CreateDirectory($fixture)
        $png = Join-Path $fixture 'one.png'
        $bitmap = [Drawing.Bitmap]::new(4, 4); try { $bitmap.SetPixel(0, 0, [Drawing.Color]::FromArgb(255, 10, 20, 30)); $bitmap.Save($png, [Drawing.Imaging.ImageFormat]::Png) } finally { $bitmap.Dispose() }
        $pixels = [DqixTextureCatalog]::Read($png)
        $assets = @([pscustomobject]@{ AssetId = 'asset:one'; SourceTexture = 'One'; PixelHash = $pixels.Hash; Path = $png; ThumbnailPath = $png; Category = 'Test'; Width = '4'; Height = '4'; OccurrenceCount = '1' })
        $occurrence = [pscustomobject]@{ AssetId = 'asset:one'; CanonicalPath = $png; Source = 'fixture'; Kind = 'tile'; SourcePath = (Join-Path $fixture 'source.bin') }
        $library = [DqixViewerLibrary]::new([Management.Automation.PSObject[]]$assets, [Management.Automation.PSObject[]]@($occurrence), $fixture, [string[]]@())
        $library.ModelOptions = New-Object DqixModelOptions
        $library.ModelOptions.Workspace = $run
        $library.ModelOptions.CodeDirectory = $Root
        $library.ModelOptions.CacheDirectory = Join-Path $run 'model-cache'
        foreach ($name in @('DqixTextureEvidence.cs','DqixAssetContainers.cs','DqixGpcVerifier.cs','DqixGp2Extractor.cs','DqixRuntimeResourceRoles.cs','DqixRawMaterialContext.cs','DqixModelGeometry.cs','DqixModelResources.cs','DqixLzDecompressor.cs','DqixAreaModelManifest.cs','DqixModelPreview.cs','DqixThumbnailIdentity.cs','DqixThumbnailGenerator.cs','DqixThumbnailMasterStore.cs','DqixThumbnailCache.cs','DqixThumbnailScheduler.cs','DqixModelRaster.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs')) {
            $sha = [Security.Cryptography.SHA256]::Create()
            $hit = @(Get-ChildItem -LiteralPath (Join-Path $Root 'src\DqixDesktop') -Recurse -File -Filter $name | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Select-Object -First 1)[0]
            try { $hash = ([BitConverter]::ToString($sha.ComputeHash([IO.File]::ReadAllBytes($hit.FullName))) -replace '-', '').ToLowerInvariant() } finally { $sha.Dispose() }
            $library.ModelOptions.HelperHashes.Add($name, $hash)
        }
        $flags = [Reflection.BindingFlags]'Instance,NonPublic'
        $browser = [DqixModelBrowser]::new($library, $library.ModelOptions)
        $null = $browser.Handle
        $type = $browser.GetType()
        $index = [DqixModelIndex]::new()
        foreach ($id in @('a', 'b')) {
            $context = [DqixModelContext]::new()
            $context.Id = $id; $context.Source = "Slime_$id.mon"; $context.OriginalId = "fixture-$id"
            $context.IndexError = 'fixture does not load'
            $index.Contexts.Add($context)
        }
        $browser.UseSelectedTextureOnly($false)
        $type.GetField('index', $flags).SetValue($browser, $index)
        $null = $type.GetMethod('Filter', $flags).Invoke($browser, [object[]]@($null))
        Assert 'S: Models synthetic index shows both models before filtering' ($browser.VisibleContextCount -eq 2 -and -not $browser.NoMatchVisible)
        $browser.SetSharedQuery('no-such-model')
        Assert 'S: zero-match Models query shows the message with the query and total' ($browser.NoMatchVisible -and $browser.NoMatchText -eq 'No models match "no-such-model". Clear search to show all 2 models.')
        Assert 'S: zero-match message offers a clear-search action' ($browser.HasClearSearch -and $null -ne $browser.Controls.Find('ModelClearSearch', $true)[0])
        $clearButton = $browser.Controls.Find('ModelClearSearch', $true)[0]
        $clearButton.PerformClick()
        $queryField = $type.GetField('query', $flags).GetValue($browser)
        Assert 'S: clear-search action clears the query, restores both models and hides the message' ($queryField.Text -eq '' -and $browser.VisibleContextCount -eq 2 -and -not $browser.NoMatchVisible)
        $browser.Dispose()
        $viewer = [DqixTextureViewer]::new($library, (Join-Path $run 'selections'))
        $viewer.SuppressErrorDialogs = $true
        $viewer.ShowInTaskbar = $false; $viewer.StartPosition = [Windows.Forms.FormStartPosition]::Manual
        $viewer.Location = New-Object Drawing.Point(-10000, -10000); $viewer.Size = New-Object Drawing.Size(1100, 700)
        $viewer.Show(); [Windows.Forms.Application]::DoEvents()
        $viewer.NavigateTo('Models'); [Windows.Forms.Application]::DoEvents()
        $searchBox = $viewer.Controls.Find('Search', $true)[0]
        $searchLabel = $viewer.Controls.Find('SearchLabel', $true)[0]
        $searchBox.Text = 'Slime'
        $viewer.GetType().GetMethod('RefreshMatches', $flags).Invoke($viewer, [object[]]@()) | Out-Null
        [Windows.Forms.Application]::DoEvents()
        $tabs = $viewer.Controls.Find('InspectorTabs', $true)[0]
        $tabs.SelectedTab = $tabs.TabPages['MonstersTab']; [Windows.Forms.Application]::DoEvents()
        Assert 'S: Models search box and label hide on the Monsters inspector tab' (-not $searchBox.Visible -and -not $searchLabel.Visible -and $searchBox.Text -eq 'Slime')
        $tabs.SelectedTab = $tabs.TabPages['EquipmentItemsTab']; [Windows.Forms.Application]::DoEvents()
        Assert 'S: Models search box and label hide on the Equipment & Items inspector tab' (-not $searchBox.Visible -and -not $searchLabel.Visible -and $searchBox.Text -eq 'Slime')
        $tabs.SelectedTab = $tabs.TabPages['ModelTab']; [Windows.Forms.Application]::DoEvents()
        Assert 'S: returning to Models restores the shared search box with the retained query' ($searchBox.Visible -and $searchLabel.Visible -and $viewer.ActiveQuery -eq 'Slime')
    } finally {
        if ($null -ne $viewer) { $viewer.Dispose() }
        Remove-Item -LiteralPath $run -Recurse -Force -ErrorAction SilentlyContinue
    }
}

if ($Test -eq 'all' -or $Test -eq 'S' -or $Test -eq 'S2') {
    # S2: a Monsters related model row opens from the prepared workspace without a ROM path, and
    # a missing workspace member gives a named workspace refusal instead of 'ROM path is required'.
    $run = Join-Path ([IO.Path]::GetTempPath()) ('dqix-s2-' + [Guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory($run)
    $env:DQIX_COMPILE_CACHE = Join-Path $run 'compile-cache'
    if (-not ('DqixModelBrowser' -as [type])) { . (Join-Path $Root 'scripts\CompileAll2.ps1') }
    $viewer = $null
    try {
        $fixture = Join-Path $run 'fixture'; [void][IO.Directory]::CreateDirectory($fixture)
        $library = [DqixViewerLibrary]::new([Management.Automation.PSObject[]]@(), [Management.Automation.PSObject[]]@(), $fixture, [string[]]@())
        $library.ModelOptions = New-Object DqixModelOptions
        $library.ModelOptions.Workspace = $run
        $library.ModelOptions.CodeDirectory = $Root
        $library.ModelOptions.CacheDirectory = Join-Path $run 'model-cache'
        foreach ($name in @('DqixTextureEvidence.cs','DqixAssetContainers.cs','DqixGpcVerifier.cs','DqixGp2Extractor.cs','DqixRuntimeResourceRoles.cs','DqixRawMaterialContext.cs','DqixModelGeometry.cs','DqixModelResources.cs','DqixLzDecompressor.cs','DqixAreaModelManifest.cs','DqixModelPreview.cs','DqixThumbnailIdentity.cs','DqixThumbnailGenerator.cs','DqixThumbnailMasterStore.cs','DqixThumbnailCache.cs','DqixThumbnailScheduler.cs','DqixModelRaster.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs')) {
            $sha = [Security.Cryptography.SHA256]::Create()
            $hit = @(Get-ChildItem -LiteralPath (Join-Path $Root 'src\DqixDesktop') -Recurse -File -Filter $name | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Select-Object -First 1)[0]
            try { $hash = ([BitConverter]::ToString($sha.ComputeHash([IO.File]::ReadAllBytes($hit.FullName))) -replace '-', '').ToLowerInvariant() } finally { $sha.Dispose() }
            $library.ModelOptions.HelperHashes.Add($name, $hash)
        }
        [void][IO.Directory]::CreateDirectory((Join-Path $run 'UNPACKED\models'))
        $modelBytes = [Text.Encoding]::ASCII.GetBytes('BMD0' + ('fixture-model-body' * 3))
        [IO.File]::WriteAllBytes((Join-Path $run 'UNPACKED\models\mon.bmd'), $modelBytes)
        $inv = Join-Path $run 'inventory.json'
        New-InventoryFile $inv ('e' * 64) @(
            @{ ResourceId = 'fat:900'; OriginalFilename = 'mon.bmd'; OriginalPath = 'models/mon.bmd'; Category = 'model'; Format = 'BMD0'; Size = $modelBytes.Length; Sha = ('e' * 64) },
            @{ ResourceId = 'fat:6451!165!1!5'; OriginalFilename = 'monster_165.bmd'; OriginalPath = 'data/data/pack_lv5/enemy.gp2!165!1!5'; Category = 'model'; Format = 'BMD0'; Size = 32; Sha = ('e' * 64) })
        $page = New-Object 'Dqix.Working.AllFilesPage'
        $rowForm = New-Object Windows.Forms.Form
        $rowForm.ShowInTaskbar = $false; $rowForm.StartPosition = [Windows.Forms.FormStartPosition]::Manual
        $rowForm.Location = New-Object Drawing.Point(-10000, -10000); $rowForm.Size = New-Object Drawing.Size(900, 600)
        $rowForm.Controls.Add($page); $rowForm.Show(); [Windows.Forms.Application]::DoEvents()
        try {
            $page.SetInventoryPath($inv)
            [void]$page.LoadInventory($inv)
            [void]$page.SelectRowById('fat:900')
            $looseRow = $page.CurrentRow
            [void]$page.SelectRowById('fat:6451!165!1!5')
            $archiveRow = $page.CurrentRow
        } finally { $rowForm.Close(); $rowForm.Dispose() }
        $viewer = [DqixTextureViewer]::new($library, (Join-Path $run 'selections'))
        $viewer.SuppressErrorDialogs = $true
        $viewer.ShowInTaskbar = $false; $viewer.StartPosition = [Windows.Forms.FormStartPosition]::Manual
        $viewer.Location = New-Object Drawing.Point(-10000, -10000); $viewer.Size = New-Object Drawing.Size(1100, 700)
        $viewer.Show(); [Windows.Forms.Application]::DoEvents()
        $looseMessage = $viewer.OpenMember($looseRow)
        Assert 'S: Monsters related loose model opens from the prepared workspace without a ROM path' ($looseMessage -eq 'Models: mon.bmd' -and $looseMessage -notmatch 'ROM path is required')
        $archiveMessage = $viewer.OpenMember($archiveRow)
        Assert 'S: missing Monsters archive model reports a named workspace refusal, not ROM path is required' ($archiveMessage -match 'not found in the prepared workspace archive' -and $archiveMessage -notmatch 'ROM path is required')
        Assert 'S: viewer model branch uses the workspace archive reader for archive rows' ([IO.File]::ReadAllText((Join-Path $Root 'src\DqixDesktop\DqixTextureViewer.cs')).Contains('TryReadArchiveMember(archivePath, memberPath)') -and [IO.File]::ReadAllText((Join-Path $Root 'src\DqixDesktop\DqixTextureViewer.cs')).Contains('OpenModelRow(row, display)'))
    } finally {
        if ($null -ne $viewer) { $viewer.Dispose() }
        Remove-Item -LiteralPath $run -Recurse -Force -ErrorAction SilentlyContinue
    }
}

Write-Output "PASS: $($script:checks) checks"
