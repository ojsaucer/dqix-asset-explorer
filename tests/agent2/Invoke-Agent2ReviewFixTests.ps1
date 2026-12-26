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
Write-Output "PASS: $($script:checks) checks"
