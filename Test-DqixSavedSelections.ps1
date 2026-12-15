<#
.SYNOPSIS
Exercises the private saved-selection backend against small immutable fixtures.
.DESCRIPTION
Run in a fresh Windows PowerShell 5.1 process. No native files, manifests or PNGs
are changed. Only a fresh TEST_VIEWER child is created.
Names are ordinal/case-sensitive, with exact Unicode retained; schema v1 JSON
is canonical and bounded. Each approved overwrite retains a unique .bak.json.
The store is dedicated: unexpected/malformed files block every operation.
#>
[CmdletBinding()]
param([string]$TestRoot)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
# A `$TestRoot=(Join-Path $PSScriptRoot ...)` param default binds empty under -File
# with [CmdletBinding()], so resolve the default here where $PSScriptRoot is populated.
if(!$TestRoot){$TestRoot=Join-Path $PSScriptRoot 'TEST_VIEWER'}
$paths = @('DqixGraphics.cs','DqixTextureCatalog.cs','DqixSpritePreview.cs',
    'DqixTextureExport.cs','DqixExportRules.cs','DqixTextureViewer.cs','DqixNitroCell.cs','DqixNitroCellView.cs','DqixDurableJson.cs','DqixPortableProject.cs','DqixResearchStore.cs','DqixResearchWorkflow.cs','DqixResearchSession.cs','DqixBrowserShellModel.cs','DqixCitationCheck.cs','DqixResearchPanel.cs','DqixPreviewTiming.cs','DqixSavedSelections.cs','DqixViewerStartup.cs',
    'DqixTextureEvidence.cs','DqixAssetContainers.cs','DqixGpcVerifier.cs','DqixLzDecompressor.cs','DqixGp2Extractor.cs','DqixRuntimeResourceRoles.cs','DqixRawMaterialContext.cs','DqixModelGeometry.cs','DqixModelResources.cs','DqixAreaModelManifest.cs','DqixAreaScenes.cs','DqixMapGeometryExport.cs','DqixCollision.cs','DqixBrowserAdapter.cs','DqixAssetCapability.cs','DqixAssetCapabilityAdapter.cs','DqixModelPreview.cs','DqixModelRaster.cs','DqixPreviewExport.cs','DqixAnimatedExport.cs','DqixRomImport.cs','DqixFonts.cs','DqixSymbols.cs',
    'DqixOverlayEvidence.cs','DqixMonsterNamingPilot.cs') |
    ForEach-Object { Join-Path $PSScriptRoot $_ }
# The Models and Player Preview tabs are part of the viewer this file compiles, so their helpers are
# bound here too; a short list fails Add-Type on the first type it cannot see.
$paths += @('DqixMovieTools.cs','DqixMobiclip.cs','DqixNarc.cs',
    'DqixPlayerAnimationSampler.cs','DqixPaletteContexts.cs','DqixAssetLinks.cs',
    'DqixEquipmentInventoryModel.cs','DqixEquipmentInventoryJson.cs','DqixPlayerPreviewSession.cs',
    'DqixPlayerCompatibilityReport.cs','DqixPlayerAnimationCapture.cs','DqixPlayerPreviewBrowser.cs',
    'DqixPlayerPreviewRenderAdapter.cs','DqixPlayerPreviewMeshProvider.cs','DqixIndexedPlayerMeshProvider.cs',
    'DqixPlayerModelContextResolver.cs','DqixExplicitMeshProvider.cs','DqixExplicitMeshManifest.cs',
    'DqixAudioBrowser.cs','DqixAudioInventory.cs','DqixPlayerPreview.cs','DqixPlayerAssemblyEvidence.cs',
    'DqixAssetCoverage.cs','DqixAllFilesBrowser.cs','DqixWork.cs') |
    ForEach-Object { Join-Path $PSScriptRoot $_ }
$runtimeFramework=[Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()
$refs=@('System.Drawing','System.Windows.Forms',
    'System.Core','System.Web.Extensions','System.Runtime.Serialization','System.Xml','System.Xml.Linq','System.Xaml',
    (Join-Path $runtimeFramework 'WPF\WindowsBase.dll'),
    (Join-Path $runtimeFramework 'WPF\PresentationCore.dll'),
    (Join-Path $runtimeFramework 'WPF\PresentationFramework.dll'),
    (Join-Path $runtimeFramework 'WPF\WindowsFormsIntegration.dll'),
    [Management.Automation.PSObject].Assembly.Location)
$cacheDirectory=$env:DQIX_COMPILE_CACHE
if(![String]::IsNullOrWhiteSpace($cacheDirectory)){
    $fingerprint=(@($paths|ForEach-Object {(Get-FileHash -LiteralPath $_).Hash}) -join ':')
    $sha=[Security.Cryptography.SHA256]::Create()
    $key=([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($fingerprint+"`n"+($refs -join "`n"))))).Replace('-','').ToLowerInvariant()
    $sha.Dispose()
    [void][IO.Directory]::CreateDirectory($cacheDirectory)
    $dll=Join-Path $cacheDirectory ('dqix-paths-'+$key+'.dll')
    if(!(Test-Path -LiteralPath $dll -PathType Leaf)){
        $mutex=New-Object Threading.Mutex($false, ('Local\DqixCompilePaths_'+$key.Substring(0,24)))
        $owned=$false
        try{
            try{$owned=$mutex.WaitOne(180000)}catch [Threading.AbandonedMutexException]{$owned=$true}
            if(!(Test-Path -LiteralPath $dll -PathType Leaf)){
                $tempDll=Join-Path $cacheDirectory ('dqix-paths-'+$key+'.'+$PID+'.'+[guid]::NewGuid().ToString('N')+'.tmp.dll')
                try{
                    Add-Type -Path $paths -ReferencedAssemblies $refs -OutputAssembly $tempDll -OutputType Library -ErrorAction Stop
                    [IO.File]::Move($tempDll,$dll)
                }finally{
                    if(Test-Path -LiteralPath $tempDll){Remove-Item -LiteralPath $tempDll -Force -ErrorAction SilentlyContinue}
                }
            }
        }finally{
            if($owned){try{$mutex.ReleaseMutex()}catch{}}
            $mutex.Dispose()
        }
    }
    foreach($ref in $refs){ if(![IO.Path]::IsPathRooted($ref)){ Add-Type -AssemblyName $ref -ErrorAction SilentlyContinue } }
    Add-Type -Path $dll -ErrorAction Stop
}else{
    Add-Type -Path $paths -ReferencedAssemblies $refs
}
$run = Join-Path ([IO.Path]::GetFullPath($TestRoot)) ('run_' + [Guid]::NewGuid().ToString('N'))
$fixture = Join-Path $run 'fixture-input'
$store = Join-Path $run 'selections'
[IO.Directory]::CreateDirectory($fixture) | Out-Null
[IO.File]::WriteAllText((Join-Path $fixture 'fixture-marker.txt'), 'Immutable selection fixture; no PNG reads required.')
$before = (Get-FileHash -LiteralPath "$fixture\fixture-marker.txt").Hash
$script:count = 0
function Assert([string]$Name, [bool]$Condition) {
    if (!$Condition) { throw "FAIL: $Name" }
    $script:count++
}
function Reject([string]$Name, [scriptblock]$Action, [string]$Message) {
    $caught = $null
    try { & $Action | Out-Null } catch { $caught = $_ }
    Assert $Name ($null -ne $caught)
    if ($Message) { Assert "$Name has actionable error" ($caught.ToString() -match $Message) }
}
function New-Library([string]$Hash = ('a' * 64), [int]$Width = 16, [int]$Height = 8, [switch]$Missing) {
    $rows = @([pscustomobject]@{AssetId='asset-a';SourceTexture='A';Category='UI';Path='a.png';
        Width=$Width;Height=$Height;PixelHash=$Hash;OccurrenceCount=0})
    if (!$Missing) {
        $rows += [pscustomobject]@{AssetId='asset-b';SourceTexture='B';Category='UI';Path='b.png';
            Width=32;Height=16;PixelHash=('b' * 64);OccurrenceCount=0}
    }
    return [DqixViewerLibrary]::new([Management.Automation.PSObject[]]$rows,
        [Management.Automation.PSObject[]]@(), $fixture, [string[]]@())
}
$scopeManifest=Join-Path $run 'scope-manifests'
$selectedRoot=Join-Path $run 'selected-input'
$unselectedRoot=Join-Path $run 'unselected-input'
foreach($path in @($scopeManifest,$selectedRoot,$unselectedRoot)){[void][IO.Directory]::CreateDirectory($path)}
$scopeRows=[Management.Automation.PSObject[]]@(
    [pscustomobject]@{AssetId='selected';SourceTexture='S';Category='UI';Path=(Join-Path $selectedRoot 's.png');Width=8;Height=8;PixelHash=('a'*64);OccurrenceCount=0},
    [pscustomobject]@{AssetId='unselected';SourceTexture='U';Category='UI';Path=(Join-Path $unselectedRoot 'u.png');Width=8;Height=8;PixelHash=('b'*64);OccurrenceCount=0}
)
$scopeLibrary=[DqixViewerLibrary]::new($scopeRows,[Management.Automation.PSObject[]]@(),$scopeManifest,[string[]]@())
Reject 'Selected-only viewer export still protects unselected source directories' {
    $scopeLibrary.Export([string[]]@('selected'),$unselectedRoot,$null,$null)
} 'protected source/library directory'
$library = New-Library
$service = [DqixSavedSelections]::new($library, $store)
Assert 'New store is empty' ($service.Names().Length -eq 0)
$service.Save('Party', [string[]]@('asset-b','asset-a','asset-b'), $false)
$again = [DqixSavedSelections]::new((New-Library), $store)
Assert 'Persistence across instances and ordinal ID deduplication' (($again.Load('Party') -join ',') -ceq 'asset-a,asset-b')
$unicode = '日本語 ' + [char]0x03A9 + ' ' + [char]::ConvertFromUtf32(0x1F409) + ' / \ : * ?'
$again.Save($unicode, [string[]]@('asset-a'), $false)
$again.Save('party', [string[]]@('asset-b'), $false)
Assert 'Exact case-sensitive names coexist' ($again.Names().Length -eq 3)
Assert 'Unicode/path-like display name round trips' ($again.Names() -ccontains $unicode)
Assert 'Unicode name is never used as a filesystem path' (@(Get-ChildItem -LiteralPath $store -Filter '*.json' |
    Where-Object { $_.Name -notmatch '^[0-9a-f]{64}\.json$' }).Count -eq 0)
Assert 'Lower-case group has distinct contents' (($again.Load('party') -join ',') -ceq 'asset-b')
Reject 'Case mismatch is not silently resolved' { $again.Load('PARTY') } 'does not exist'
$names = $again.Names()
$sorted = [string[]]$names.Clone()
[Array]::Sort($sorted, [StringComparer]::Ordinal)
Assert 'Names sorted ordinally' (($names -join '|') -ceq ($sorted -join '|'))
Reject 'Overwrite requires explicit approval' { $again.Save('Party', [string[]]@('asset-a'), $false) } 'overwrite'
Assert 'Rejected overwrite preserves prior group' ($again.Load('Party').Length -eq 2)
$oldPath = @(Get-ChildItem -LiteralPath $store -Filter '*.json' | Where-Object {
    (Get-Content -LiteralPath $_.FullName -Raw | ConvertFrom-Json).Name -ceq 'Party'
})[0].FullName
$oldBytes = [IO.File]::ReadAllText($oldPath)
$again.Save('Party', [string[]]@('asset-a'), $true)
Assert 'Approved overwrite persists' (($again.Load('Party') -join ',') -ceq 'asset-a')
$backups = @(Get-ChildItem -LiteralPath $store -Filter '*.bak.json')
Assert 'Approved overwrite retains exact prior contents' ($backups.Count -eq 1 -and [IO.File]::ReadAllText($backups[0].FullName) -ceq $oldBytes)
$again.Save('Party', [string[]]@('asset-a'), $true)
Assert 'Repeated overwrite never loses older backups' (@(Get-ChildItem -LiteralPath $store -Filter '*.bak.json').Count -eq 2)
Assert 'Deterministic serialization' ([IO.File]::ReadAllText($oldPath) -ceq '{"SchemaVersion":1,"Name":"Party","Assets":[{"AssetId":"asset-a","PixelHash":"' + ('a' * 64) + '","Width":16,"Height":8}]}')
Assert 'Backups are not extra display names' ($again.Names().Length -eq 3)
foreach ($badName in @('', ' ', ' trailing ', ("x`n"), ('x' * 257), ([string][char]0xD800))) {
    Reject 'Invalid/empty/overlong name rejected' { $again.Save($badName, [string[]]@('asset-a'), $false) } 'Invalid'
}
Reject 'Empty selection rejected' { $again.Save('Empty', [string[]]@(), $false) } 'requires'
Reject 'Null selection rejected' { $again.Save('Null', $null, $false) } 'requires'
Reject 'Unknown canonical ID rejected on save' { $again.Save('Unknown', [string[]]@('asset-z'), $false) } 'Unknown'
Reject 'ID case mismatch rejected on save' { $again.Save('Unknown', [string[]]@('ASSET-A'), $false) } 'Unknown'
Reject 'Oversized input array rejected' { $again.Save('Large', [string[]]::new(100001), $false) } 'requires'
Reject 'Invalid canonical hash rejects construction' { [DqixSavedSelections]::new((New-Library -Hash 'broken'), "$run\bad-canonical") } 'identity'
$staleHash = [DqixSavedSelections]::new((New-Library -Hash ('c' * 64)), $store)
$staleWidth = [DqixSavedSelections]::new((New-Library -Width 17), $store)
$staleHeight = [DqixSavedSelections]::new((New-Library -Height 9), $store)
$missingStore = "$run\missing-fixture-groups"
([DqixSavedSelections]::new($library, $missingStore)).Save('Both', [string[]]@('asset-a','asset-b'), $false)
$missing = [DqixSavedSelections]::new((New-Library -Missing), $missingStore)
Reject 'Exact changed pixel hash rejected' { $staleHash.Load('Party') } 'stale'
Reject 'Hash casing is exact identity' { ([DqixSavedSelections]::new((New-Library -Hash ('A' * 64)), $store)).Load('Party') } 'stale'
Reject 'Changed width rejected' { $staleWidth.Load('Party') } 'stale'
Reject 'Changed height rejected' { $staleHeight.Load('Party') } 'stale'
Reject 'Missing ID rejects entire multi-entry group' { $missing.Load('Both') } 'missing canonical'
Assert 'Stale groups remain discoverable for explicit replacement' ($staleHash.Names() -ccontains 'Party')
$picks = [DqixViewerSelection]::new($library)
$picks.Set('asset-b', $true)
try {
    $ids = $staleHash.Load('Party')
    $picks.Clear()
    foreach ($id in $ids) { $picks.Set($id, $true) }
} catch {}
Assert 'Rejected load leaves caller picks intact' ($picks.Contains('asset-b') -and $picks.Count -eq 1)
$loaded = $again.Load('Party')
$picks.Clear()
foreach ($id in $loaded) { $picks.Set($id, $true) }
Assert 'Successful load supports replace not append' ($picks.Contains('asset-a') -and !$picks.Contains('asset-b') -and $picks.Count -eq 1)
$lock = [IO.File]::Open("$store\.saved-selections.lock", [IO.FileMode]::Open, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
try {
    Reject 'Concurrent save fails explicitly' { $again.Save('Busy', [string[]]@('asset-a'), $false) } 'busy'
    Reject 'Concurrent load fails explicitly' { $again.Load('Party') } 'busy'
    Reject 'Concurrent enumeration fails explicitly' { $again.Names() } 'busy'
} finally { $lock.Dispose() }
Assert 'Store resumes after concurrency error' ($again.Load('Party').Length -eq 1)
$good = [IO.File]::ReadAllText($oldPath)
$corruptions = @(
    '',
    '{"SchemaVersion":',
    $good.Replace('"SchemaVersion":1', '"SchemaVersion":2'),
    $good.Replace('"SchemaVersion":1', '"SchemaVersion":1,"SchemaVersion":1'),
    $good.Replace('"Name":"Party"', '"Name":"Different"'),
    $good.Replace('"Width":16', '"Width":0'),
    $good.Replace('"Height":8', '"Height":"8"'),
    $good.Replace(('a' * 64), 'bad-hash'),
    $good.Replace('"AssetId":"asset-a"', '"AssetId":"missing-id"'),
    $good.Replace('"Assets":[', '"Unexpected":true,"Assets":['),
    ($good + ' trailing'),
    (' ' + $good),
    $good.Replace('"Assets":[', '"Assets":[' + ($good | ConvertFrom-Json).Assets[0].ToString() + ','),
    $good.Replace('"Assets":[', '"Assets":[').Replace(']}', ',' + $good.Substring($good.IndexOf('{"AssetId"'), $good.Length - $good.IndexOf('{"AssetId"') - 2) + ']}')
)
foreach ($bad in $corruptions) {
    [IO.File]::WriteAllText($oldPath, $bad, [Text.UTF8Encoding]::new($false))
    try { Reject 'Corrupt schema/identity rejected on load' { $again.Load('Party') } '' }
    finally { [IO.File]::WriteAllText($oldPath, $good, [Text.UTF8Encoding]::new($false)) }
}
[IO.File]::WriteAllText($oldPath, '{broken')
try {
    Reject 'Malformed file not hidden by Names' { $again.Names() } ''
    Reject 'Approved overwrite cannot silently discard malformed state' { $again.Save('Party', [string[]]@('asset-a'), $true) } ''
    Reject 'Save cannot hide another malformed group' { $again.Save('Other', [string[]]@('asset-a'), $false) } ''
} finally { [IO.File]::WriteAllText($oldPath, $good, [Text.UTF8Encoding]::new($false)) }
[IO.File]::WriteAllBytes($oldPath, [byte[]]@(0xff,0xfe,0xff))
try { Reject 'Invalid UTF8 rejected' { $again.Load('Party') } '' }
finally { [IO.File]::WriteAllText($oldPath, $good, [Text.UTF8Encoding]::new($false)) }
[IO.File]::WriteAllText($oldPath, ('x' * (8 * 1024 * 1024 + 1)))
try { Reject 'Overlong persisted JSON rejected' { $again.Load('Party') } 'overlong' }
finally { [IO.File]::WriteAllText($oldPath, $good, [Text.UTF8Encoding]::new($false)) }
$unexpected = "$store\unrecognized.json"
[IO.File]::WriteAllText($unexpected, '{}')
try { Reject 'Unexpected file is not silently swallowed' { $again.Names() } 'Unexpected' }
finally { [IO.File]::Delete($unexpected) }
$backup = $backups[0].FullName
$backupGood = [IO.File]::ReadAllText($backup)
[IO.File]::WriteAllText($backup, '{}')
try { Reject 'Malformed backup also propagates' { $again.Names() } '' }
finally { [IO.File]::WriteAllText($backup, $backupGood, [Text.UTF8Encoding]::new($false)) }
foreach ($destination in @($fixture, "$fixture\groups", "$run\TEXTURE_LIBRARY\groups",
    "$run\UNPACKED\groups", "$run\native\groups", "$run\sources\groups", $run,
    (Join-Path $PSScriptRoot 'TEXTURE_LIBRARY\saved-group-test'),
    (Join-Path $PSScriptRoot 'UNPACKED\saved-group-test'))) {
    Reject 'Protected destination rejected before any write' { [DqixSavedSelections]::new($library, $destination) } 'protected'
}
$work = "$run\TEXTURE_LIBRARY_V2.work\viewer-user-selections"
Assert 'Separate work-directory store permitted' (([DqixSavedSelections]::new($library, $work)).Names().Length -eq 0)
$userData = "$run\VIEWER_USER_DATA\selections"
Assert 'Workspace user-data layout permitted' (([DqixSavedSelections]::new($library, $userData)).Names().Length -eq 0)
$verified = "$run\verified-fixture"
[IO.Directory]::CreateDirectory($verified) | Out-Null
[IO.File]::WriteAllText("$verified\assets.csv", 'Fixture only')
Reject 'Manifest-marker ancestor rejected' { [DqixSavedSelections]::new($library, "$verified\groups") } 'manifest'
$junction = "$run\junction"
& $env:ComSpec /c "mklink /J `"$junction`" `"$store`"" | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Could not create fixture junction for reparse-path tests.' }
try {
    Reject 'Junction store rejected' { [DqixSavedSelections]::new($library, $junction) } 'Reparse'
    Reject 'Junction ancestor rejected' { [DqixSavedSelections]::new($library, "$junction\child") } 'Reparse'
} finally { [IO.Directory]::Delete($junction) }
Assert 'Input fixture remains byte-identical' ((Get-FileHash -LiteralPath "$fixture\fixture-marker.txt").Hash -eq $before)
Assert 'No pending files remain' (@(Get-ChildItem -LiteralPath $store -Force -Filter '*.pending').Count -eq 0)
Assert 'Final persistent store reloads all display names' (([DqixSavedSelections]::new($library, $store)).Names().Length -eq 3)
$reportPath = Join-Path $run 'saved-selections-test-report.json'
$report = [pscustomobject]@{Passed=$script:count;Failed=0;FixtureDirectory=$run;NativeFilesModified=$false;
    ReportPath=$reportPath;CompletedUtc=[DateTime]::UtcNow.ToString('o')}
[IO.File]::WriteAllText($reportPath, ($report | ConvertTo-Json -Depth 4), [Text.UTF8Encoding]::new($false))
$report
