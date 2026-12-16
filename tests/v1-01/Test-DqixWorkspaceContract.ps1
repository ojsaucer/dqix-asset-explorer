# V1.0 Phase A proof: one workspace contract, and an old workspace that keeps working.
# The contract type is compiled as it ships. A mock of the real prepared layout is inspected and then
# adopted; every other file must keep its bytes. The real prepared workspace is read, never written.
# Real runs only.
param(
    [string]$WorkspacePath = $env:DQIX_V1_WORKSPACE
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if (-not $WorkspacePath) { $WorkspacePath = 'C:\Users\johnn\Desktop\dqix-ws-nops2' }
$sha16 = 'a5bbe96f69256d97'
$sha64 = 'a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32'
$id = [Guid]::NewGuid().ToString('N').Substring(0, 8)
$run = Join-Path (Join-Path $env:TEMP 'v1-01') ('ws-' + $id)
New-Item -ItemType Directory -Path $run -Force | Out-Null
$script:checks = 0
function Assert([string]$Name, [bool]$Ok) {
    if (-not $Ok) { throw "FAIL: $Name" }
    $script:checks++
    Write-Host "PASS: $Name"
}
function Refused([scriptblock]$Action) {
    $message = $null
    try { & $Action | Out-Null } catch {
        $message = $_.Exception.Message
        if ($_.Exception.InnerException) { $message += ' ' + $_.Exception.InnerException.Message }
    }
    return $message
}
function Files([string]$Root) {
    $map = @{}
    foreach ($file in [System.IO.Directory]::GetFiles($Root, '*', [System.IO.SearchOption]::AllDirectories)) {
        $rel = $file.Substring($Root.Length + 1)
        $map[$rel] = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash + ':' + (Get-Item -LiteralPath $file).Length
    }
    return $map
}
function Unchanged([hashtable]$Before, [hashtable]$After) {
    foreach ($key in $Before.Keys) {
        if (-not $After.ContainsKey($key)) { return $false }
        if ($After[$key] -ne $Before[$key]) { return $false }
    }
    return $true
}
function Invoke-WriteRecord([string]$Folder, [string]$Workspace) {
    $arguments = @($Folder, $Workspace, $null)
    $ok = [Dqix.Working.WorkspaceLocator].GetMethod('WriteRecord').Invoke($null, $arguments)
    return [pscustomobject]@{ Ok = $ok; Error = $arguments[2] }
}
function Read-Preferences([string]$Root) {
    $arguments = @($Root, $null, $null)
    $null = [Dqix.Working.DqixWorkspaceContract].GetMethod('ReadPreferences').Invoke($null, $arguments)
    return [pscustomobject]@{ Dark = $arguments[1]; MapAreaAutoSelect = $arguments[2] }
}

Write-Host "Evidence: $run"
$contract = Join-Path $repo 'src/DqixDesktop/Workspace/WorkspaceContract.cs'
$atomic = Join-Path $repo 'src/DqixDesktop/Preparation/AtomicFile.cs'
$runtimeLayout = Join-Path $repo 'src/DqixDesktop/Workspace/RuntimeLayout.cs'
$locator = Join-Path $repo 'src/DqixDesktop/Workspace/WorkspaceLocator.cs'
if ($null -eq ('Dqix.Working.DqixWorkspaceContract' -as [type])) {
    $serializerStub = Join-Path $run 'DqixJsonSerializerStub.cs'
    $stubText = @'
using System.Collections.Generic;
using System.Web.Script.Serialization;
namespace Dqix.Data
{
    public sealed class DqixJsonSerializer
    {
        public object DeserializeObject(string json)
        {
            return new JavaScriptSerializer().DeserializeObject(json);
        }
    }
}
'@
    [IO.File]::WriteAllText($serializerStub, $stubText, (New-Object Text.UTF8Encoding($false)))
    Add-Type -Path @($contract, $atomic, $runtimeLayout, $locator, $serializerStub) -ReferencedAssemblies @('System.Web.Extensions')
    Write-Host 'compile ok'
}
Assert 'the contract type compiles as it ships' ($null -ne ('Dqix.Working.DqixWorkspaceContract' -as [type]))
Assert 'the path rule it reuses compiles too' ($null -ne ('Dqix.Preparation.AtomicFile' -as [type]))
Assert 'the workspace locator compiles too' ($null -ne ('Dqix.Working.WorkspaceLocator' -as [type]))

# ---- 1. A mock workspace with the layout of the real prepared workspace ----
$mock = Join-Path $run 'old-workspace'
$scope = Join-Path $mock $sha16
$build = Join-Path $scope 'b-aaaa11112222'
foreach ($folder in @($build, (Join-Path $build 'checkpoint'), (Join-Path $build 'UNPACKED'), (Join-Path $build 'startup-cache'),
    (Join-Path $mock 'VIEWER_USER_DATA'), (Join-Path $mock 'VIEWER_USER_DATA/selections'), (Join-Path $mock 'VIEWER_USER_DATA/preferences'), (Join-Path $mock 'preferences'),
    (Join-Path $mock 'startup-cache'))) {
    New-Item -ItemType Directory -Path $folder -Force | Out-Null
}
$identityText = '{"SchemaVersion":1,"Kind":"dqix-rom-scope","RomSHA256":"' + $sha64 + '"}'
Set-Content -LiteralPath (Join-Path $scope 'rom-identity.json') -Value $identityText -Encoding ASCII
$checkpoint = Join-Path $build 'checkpoint/viewer-checkpoint.json'
Set-Content -LiteralPath $checkpoint -Value '{"SchemaVersion":1,"Status":"validated","CanonicalAssets":2}' -Encoding ASCII
Set-Content -LiteralPath (Join-Path $build 'startup-cache/catalog.bin') -Value 'catalog' -Encoding ASCII
Set-Content -LiteralPath (Join-Path $build 'UNPACKED/arm9.bin') -Value 'arm9' -Encoding ASCII
Set-Content -LiteralPath (Join-Path $mock 'VIEWER_USER_DATA/selections/selections.json') -Value '{}' -Encoding ASCII
Set-Content -LiteralPath (Join-Path $mock 'preferences/viewer-preferences.json') -Value '{"SchemaVersion":1,"DarkMode":true}' -Encoding ASCII
Set-Content -LiteralPath (Join-Path $mock 'VIEWER_USER_DATA/preferences/viewer-preferences.json') -Value '{"SchemaVersion":1,"DarkMode":true}' -Encoding ASCII
Set-Content -LiteralPath (Join-Path $mock 'startup-cache/catalog.bin') -Value 'catalog' -Encoding ASCII
$beforeFiles = Files $mock
Assert 'the mock has the real shape' ((Test-Path -LiteralPath $checkpoint) -and ($beforeFiles.Count -eq 8))

# ---- 1b. R1: the workspace-choice record lives in user data, with a beside-exe fallback ----
$userData = [Dqix.Working.WorkspaceLocator]::UserDataFolder()
$localAppData = [Environment]::GetFolderPath([Environment+SpecialFolder]::LocalApplicationData)
Assert 'the user-data folder is under LocalAppData' ($null -ne $userData -and $userData.StartsWith($localAppData, [StringComparison]::OrdinalIgnoreCase) -and (Split-Path -Leaf $userData) -eq 'DQIXAssetExplorer')
$userRecord = Join-Path $run 'user-data-record'
$userWorkspace = Join-Path $run 'workspace-user'
New-Item -ItemType Directory -Path $userWorkspace -Force | Out-Null
$written = Invoke-WriteRecord $userRecord $userWorkspace
Assert 'WriteRecord writes the record into the chosen user-data folder' ($written.Ok -and (Test-Path -LiteralPath (Join-Path $userRecord 'workspace.json') -PathType Leaf))
$recordText = Get-Content -LiteralPath (Join-Path $userRecord 'workspace.json') -Raw
$recordJson = $recordText | ConvertFrom-Json
Assert 'the record is valid JSON with the last-workspace shape' ($recordJson.SchemaVersion -eq 1 -and $recordJson.Kind -ceq 'dqix-last-workspace' -and $recordJson.Workspace -ceq $userWorkspace -and $recordJson.Created -match '^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\dZ$')
Assert 'ReadRecord reads the saved workspace back' (([Dqix.Working.WorkspaceLocator]::ReadRecord($userRecord)) -ceq $userWorkspace)
$contractNotRecord = Join-Path $run 'contract-not-record'
New-Item -ItemType Directory -Path $contractNotRecord -Force | Out-Null
Set-Content -LiteralPath (Join-Path $contractNotRecord 'workspace.json') -Value '{"SchemaVersion":1,"Kind":"dqix-workspace"}' -Encoding ASCII
Assert 'a workspace contract file is not read as a choice record' ($null -eq ([Dqix.Working.WorkspaceLocator]::ReadRecord($contractNotRecord)))
$emptyUserData = Join-Path $run 'empty-user-data'
New-Item -ItemType Directory -Path $emptyUserData -Force | Out-Null
$codeFolder = Join-Path $run 'code-folder'
New-Item -ItemType Directory -Path $codeFolder -Force | Out-Null
$besideWorkspace = Join-Path $run 'workspace-beside'
New-Item -ItemType Directory -Path $besideWorkspace -Force | Out-Null
$besideWritten = Invoke-WriteRecord $codeFolder $besideWorkspace
Assert 'the test can write a legacy beside-exe record' ($besideWritten.Ok)
Assert 'ReadSavedWorkspace falls back to the beside-exe record when user data has none' (([Dqix.Working.WorkspaceLocator]::ReadSavedWorkspace($codeFolder, $emptyUserData)) -ceq $besideWorkspace)
Assert 'the user-data record takes precedence over the beside-exe one' (([Dqix.Working.WorkspaceLocator]::ReadSavedWorkspace($codeFolder, $userRecord)) -ceq $userWorkspace)
$savedWorkspaceEnv = $env:DQIX_WORKSPACE
$savedViewerEnv = $env:DQIX_VIEWER_WORKSPACE
try {
    Remove-Item Env:DQIX_WORKSPACE -ErrorAction SilentlyContinue
    Remove-Item Env:DQIX_VIEWER_WORKSPACE -ErrorAction SilentlyContinue
    $resolvedBeside = [Dqix.Working.WorkspaceLocator]::Resolve('', $codeFolder, $emptyUserData)
    Assert 'Resolve uses the beside-exe record when no workspace is named and user data has none' ($resolvedBeside.Source -eq 'record' -and $resolvedBeside.Workspace -ceq $besideWorkspace)
    $resolvedUser = [Dqix.Working.WorkspaceLocator]::Resolve('', $codeFolder, $userRecord)
    Assert 'Resolve uses the user-data record before a beside-exe record' ($resolvedUser.Source -eq 'record' -and $resolvedUser.Workspace -ceq $userWorkspace)
} finally {
    if ($null -eq $savedWorkspaceEnv) { Remove-Item Env:DQIX_WORKSPACE -ErrorAction SilentlyContinue } else { $env:DQIX_WORKSPACE = $savedWorkspaceEnv }
    if ($null -eq $savedViewerEnv) { Remove-Item Env:DQIX_VIEWER_WORKSPACE -ErrorAction SilentlyContinue } else { $env:DQIX_VIEWER_WORKSPACE = $savedViewerEnv }
}
$missingRecordDir = Join-Path $run 'record-missing-workspace'
$missingRecordWorkspace = Join-Path $run 'workspace-missing'
$missingWritten = Invoke-WriteRecord $missingRecordDir $missingRecordWorkspace
Assert 'a record naming a missing workspace reads as no record' ($missingWritten.Ok -and $null -eq ([Dqix.Working.WorkspaceLocator]::ReadRecord($missingRecordDir)))

# ---- 2. Reading an old workspace changes nothing ----
$legacy = [Dqix.Working.DqixWorkspaceContract]::Inspect($mock)
Assert 'an old workspace reads as legacy' ($legacy.Layout -eq 'legacy')
Assert 'it reports that it was not adopted' ($legacy.Adopted -eq $false)
Assert 'its cache folder is the one that exists' ($legacy.Cache -eq (Join-Path $mock 'startup-cache'))
Assert 'its settings folder is the one that exists' ($legacy.Settings -eq (Join-Path $mock 'preferences'))
Assert 'its viewer folder is the one that exists' ($legacy.Viewer -eq (Join-Path $mock 'VIEWER_USER_DATA'))
Assert 'it names all three mapped folders' ($legacy.Mapped.Count -eq 3)
$legacyScope = [Dqix.Working.DqixWorkspaceContract]::RomScope($legacy, $sha64)
Assert 'its ROM scope is the hash folder at the root' ($legacyScope -eq $scope)
$legacyBuilds = [Dqix.Working.DqixWorkspaceContract]::ExistingBuilds($legacy, $sha64)
Assert 'it finds the one prepared generation' (($legacyBuilds.Count -eq 1) -and ($legacyBuilds[0] -eq $build))
Assert 'reading wrote no contract file' (-not (Test-Path -LiteralPath (Join-Path $mock 'workspace.json')))
Assert 'reading changed no byte of the workspace' (Unchanged $beforeFiles (Files $mock))

# ---- 3. Adopting in place writes one file and moves nothing ----
$adopted = [Dqix.Working.DqixWorkspaceContract]::Adopt($mock)
$afterFiles = Files $mock
Assert 'adoption reports the contract layout' ($adopted.Layout -eq 'contract')
Assert 'adoption records that it was in place' ($adopted.Adopted -eq $true)
Assert 'adoption added exactly one file' ($afterFiles.Count -eq ($beforeFiles.Count + 1))
Assert 'that one file is workspace.json' ($afterFiles.ContainsKey('workspace.json'))
Assert 'adoption kept every earlier byte' (Unchanged $beforeFiles $afterFiles)
Assert 'the cache folder is the same after adoption' ($adopted.Cache -eq $legacy.Cache)
Assert 'the settings folder is the same after adoption' ($adopted.Settings -eq $legacy.Settings)
Assert 'the viewer folder is the same after adoption' ($adopted.Viewer -eq $legacy.Viewer)
Assert 'the ROM scope is the same after adoption' (([Dqix.Working.DqixWorkspaceContract]::RomScope($adopted, $sha64)) -eq $legacyScope)
$adoptedBuilds = [Dqix.Working.DqixWorkspaceContract]::ExistingBuilds($adopted, $sha64)
Assert 'the prepared generation is still found' (($adoptedBuilds.Count -eq 1) -and ($adoptedBuilds[0] -eq $build))
$contractText = Get-Content -LiteralPath (Join-Path $mock 'workspace.json') -Raw
Assert 'the file names schema 1 and the workspace kind' (($contractText -match '"SchemaVersion":\s*1') -and ($contractText -match '"Kind":\s*"dqix-workspace"'))
Assert 'the file records adoption in place' ($contractText -match '"Layout":\s*"adopted-in-place"')
Assert 'the file names the folders that are really here' (($contractText -match '"Viewer":\s*"VIEWER_USER_DATA"') -and ($contractText -match '"Cache":\s*"startup-cache"') -and ($contractText -match '"Settings":\s*"preferences"'))

$firstBytes = (Get-FileHash -LiteralPath (Join-Path $mock 'workspace.json') -Algorithm SHA256).Hash
$again = [Dqix.Working.DqixWorkspaceContract]::Adopt($mock)
$secondBytes = (Get-FileHash -LiteralPath (Join-Path $mock 'workspace.json') -Algorithm SHA256).Hash
Assert 'a second adoption changes no byte' ($firstBytes -eq $secondBytes)
Assert 'a second adoption reports the same folders' (($again.Cache -eq $adopted.Cache) -and ($again.Viewer -eq $adopted.Viewer))

# ---- 3b. The theme is one field of workspace.json, and an old file is migrated ----
$mockLegacy = [Dqix.Working.DqixWorkspaceContract]::Inspect($mock)
Assert 'before migration the theme is read from the older file' (($legacy.DarkMode -eq $true) -and $legacy.DarkModeFromLegacy)
Assert 'adoption carries that theme into workspace.json' (($adopted.DarkMode -eq $true) -and (-not $adopted.DarkModeFromLegacy))
Assert 'the theme is named in the one file' ($contractText -match '"DarkMode"\s*:\s*true')
Assert 'and it is read back from that file' ($adopted.PreferencesSource -eq (Join-Path $mock 'workspace.json'))

# A workspace.json written by an earlier build has no Preferences field: that is the upgrade path.
$oldStyle = Join-Path $run 'old-style'
foreach ($folder in @('VIEWER_USER_DATA', 'VIEWER_USER_DATA/preferences', 'Settings')) {
    New-Item -ItemType Directory -Path (Join-Path $oldStyle $folder) -Force | Out-Null
}
Set-Content -LiteralPath (Join-Path $oldStyle 'VIEWER_USER_DATA/preferences/viewer-preferences.json') -Value '{"SchemaVersion":1,"DarkMode":true}' -Encoding ASCII
Set-Content -LiteralPath (Join-Path $oldStyle 'workspace.json') -Value '{"SchemaVersion":1,"Kind":"dqix-workspace","Layout":"adopted-in-place","Folders":{"Viewer":"VIEWER_USER_DATA"}}' -Encoding ASCII
$oldStyleBefore = (Get-FileHash -LiteralPath (Join-Path $oldStyle 'workspace.json') -Algorithm SHA256).Hash
$upgraded = [Dqix.Working.DqixWorkspaceContract]::Upgrade($oldStyle)
$upgradedText = Get-Content -LiteralPath (Join-Path $oldStyle 'workspace.json') -Raw
Assert 'after migration the theme comes from workspace.json' (($mockLegacy.DarkMode -eq $true) -and (-not $mockLegacy.DarkModeFromLegacy))
Assert 'an upgrade adds the theme field' ($upgradedText -match '"Preferences"\s*:\s*\{[\s\S]*"DarkMode"\s*:\s*true')
Assert 'an upgrade keeps the folders the old file recorded' (($upgradedText -match '"Viewer"\s*:\s*"VIEWER_USER_DATA"') -and ($upgraded.Viewer -eq (Join-Path $oldStyle 'VIEWER_USER_DATA')))
Assert 'an upgrade changes the file it upgraded' ($oldStyleBefore -ne (Get-FileHash -LiteralPath (Join-Path $oldStyle 'workspace.json') -Algorithm SHA256).Hash)
Assert 'the upgraded theme reads back from workspace.json' (($upgraded.DarkMode -eq $true) -and ($upgraded.PreferencesSource -eq (Join-Path $oldStyle 'workspace.json')))
$upgradeBytes = (Get-FileHash -LiteralPath (Join-Path $oldStyle 'workspace.json') -Algorithm SHA256).Hash
$null = [Dqix.Working.DqixWorkspaceContract]::Upgrade($oldStyle)
Assert 'a second upgrade changes no byte' ($upgradeBytes -eq (Get-FileHash -LiteralPath (Join-Path $oldStyle 'workspace.json') -Algorithm SHA256).Hash)
Assert 'a stored theme is written to the one file' ([Dqix.Working.DqixWorkspaceContract]::StoreDarkMode($oldStyle, $false))
$storedBack = [Dqix.Working.DqixWorkspaceContract]::Inspect($oldStyle)
Assert 'the stored theme reads back' ($storedBack.DarkMode -eq $false)
Remove-Item -LiteralPath (Join-Path $oldStyle 'VIEWER_USER_DATA/preferences/viewer-preferences.json') -Force
$afterRemoval = [Dqix.Working.DqixWorkspaceContract]::Inspect($oldStyle)
Assert 'the theme survives the deletion of the old file' ($afterRemoval.DarkMode -eq $false)
Assert 'the old file is not recreated' (-not (Test-Path -LiteralPath (Join-Path $oldStyle 'VIEWER_USER_DATA/preferences/viewer-preferences.json')))

# ---- 3c. R4: optional MapAreaAutoSelect in Preferences, old files and legacy fallback ----
$prefsRoot = Join-Path $run 'preferences-contract'
New-Item -ItemType Directory -Path $prefsRoot -Force | Out-Null
$prefsFile = Join-Path $prefsRoot 'workspace.json'
Set-Content -LiteralPath $prefsFile -Value '{"SchemaVersion":1,"Kind":"dqix-workspace","Layout":"adopted-in-place","Folders":{"Viewer":"VIEWER_USER_DATA"},"Preferences":{"DarkMode":true}}' -Encoding ASCII
$oldPrefs = Read-Preferences $prefsRoot
Assert 'an old workspace.json with only DarkMode reads MapAreaAutoSelect as absent' ($oldPrefs.Dark -eq $true -and $null -eq $oldPrefs.MapAreaAutoSelect)
Assert 'StorePreferences adds the optional field and reports success' ([Dqix.Working.DqixWorkspaceContract]::StorePreferences($prefsRoot, $true, $true))
$prefsText = Get-Content -LiteralPath $prefsFile -Raw
$prefsJson = $prefsText | ConvertFrom-Json
Assert 'workspace.json stays valid JSON with both viewer preferences' ($prefsJson.Preferences.DarkMode -eq $true -and $prefsJson.Preferences.MapAreaAutoSelect -eq $true)
Assert 'StorePreferences keeps the existing contract fields' ($prefsJson.SchemaVersion -eq 1 -and $prefsJson.Kind -ceq 'dqix-workspace' -and $prefsJson.Folders.Viewer -ceq 'VIEWER_USER_DATA')
$storedPrefs = Read-Preferences $prefsRoot
Assert 'both preferences read back from the same file' ($storedPrefs.Dark -eq $true -and $storedPrefs.MapAreaAutoSelect -eq $true)
[void][Dqix.Working.DqixWorkspaceContract]::StorePreferences($prefsRoot, $false, $true)
$updatedPrefs = Read-Preferences $prefsRoot
Assert 'updating one preference keeps the other' ($updatedPrefs.Dark -eq $false -and $updatedPrefs.MapAreaAutoSelect -eq $true)
[void][Dqix.Working.DqixWorkspaceContract]::StoreDarkMode($prefsRoot, $true)
$darkPrefs = Read-Preferences $prefsRoot
Assert 'StoreDarkMode still updates the theme and keeps MapAreaAutoSelect' ($darkPrefs.Dark -eq $true -and $darkPrefs.MapAreaAutoSelect -eq $true)
$noPrefs = Join-Path $run 'preferences-absent'
New-Item -ItemType Directory -Path (Join-Path $noPrefs 'VIEWER_USER_DATA/preferences') -Force | Out-Null
Set-Content -LiteralPath (Join-Path $noPrefs 'workspace.json') -Value '{"SchemaVersion":1,"Kind":"dqix-workspace","Layout":"adopted-in-place","Folders":{"Viewer":"VIEWER_USER_DATA"}}' -Encoding ASCII
Set-Content -LiteralPath (Join-Path $noPrefs 'VIEWER_USER_DATA/preferences/viewer-preferences.json') -Value '{"SchemaVersion":1,"DarkMode":true,"MapAreaAutoSelect":true}' -Encoding ASCII
$absentPrefs = Read-Preferences $noPrefs
Assert 'a workspace.json without Preferences reads both fields as absent for legacy fallback' ($null -eq $absentPrefs.Dark -and $null -eq $absentPrefs.MapAreaAutoSelect)
$noPrefsPaths = [Dqix.Working.DqixWorkspaceContract]::Inspect($noPrefs)
Assert 'the legacy viewer preferences still supply the theme when workspace.json has none' ($noPrefsPaths.DarkMode -eq $true -and $noPrefsPaths.DarkModeFromLegacy)
Assert 'StorePreferences adds both fields to a workspace.json with no Preferences section' ([Dqix.Working.DqixWorkspaceContract]::StorePreferences($noPrefs, $true, $false))
$added = Get-Content -LiteralPath (Join-Path $noPrefs 'workspace.json') -Raw | ConvertFrom-Json
Assert 'the added Preferences section keeps the old file valid and records both fields' ($added.Preferences.DarkMode -eq $true -and $added.Preferences.MapAreaAutoSelect -eq $false -and $added.Kind -ceq 'dqix-workspace')
$legacyOnly = Join-Path $run 'legacy-only'
New-Item -ItemType Directory -Path (Join-Path $legacyOnly 'VIEWER_USER_DATA/preferences') -Force | Out-Null
$legacyPrefs = Join-Path $legacyOnly 'VIEWER_USER_DATA/preferences/viewer-preferences.json'
Set-Content -LiteralPath $legacyPrefs -Value '{"SchemaVersion":1,"DarkMode":true,"MapAreaAutoSelect":true}' -Encoding ASCII
$legacyHash = (Get-FileHash -LiteralPath $legacyPrefs -Algorithm SHA256).Hash
Assert 'StorePreferences returns false when no workspace contract exists so the legacy store is used' (-not [Dqix.Working.DqixWorkspaceContract]::StorePreferences($legacyOnly, $false, $false))
Assert 'the legacy preference file does not change and no contract is created' (((Get-FileHash -LiteralPath $legacyPrefs -Algorithm SHA256).Hash -eq $legacyHash) -and -not (Test-Path -LiteralPath (Join-Path $legacyOnly 'workspace.json')))
$legacyPaths = [Dqix.Working.DqixWorkspaceContract]::Inspect($legacyOnly)
Assert 'the legacy preference file still supplies the theme for an unadopted workspace' ($legacyPaths.DarkMode -eq $true -and $legacyPaths.DarkModeFromLegacy)

# A build that does not know the file still reads the workspace as it was.
Remove-Item -LiteralPath (Join-Path $mock 'workspace.json') -Force
$reverted = [Dqix.Working.DqixWorkspaceContract]::Inspect($mock)
Assert 'deleting the file returns the old reading' ($reverted.Layout -eq 'legacy')
Assert 'the old reading keeps the same folders' (($reverted.Cache -eq $legacy.Cache) -and ($reverted.Viewer -eq $legacy.Viewer))
Assert 'the workspace is byte for byte what it was' (Unchanged $beforeFiles (Files $mock))

# ---- 4. A workspace made under the contract ----
$fresh = Join-Path $run 'new-workspace'
New-Item -ItemType Directory -Path $fresh -Force | Out-Null
$made = [Dqix.Working.DqixWorkspaceContract]::Adopt($fresh)
$freshText = Get-Content -LiteralPath (Join-Path $fresh 'workspace.json') -Raw
Assert 'a fresh workspace adopts with no legacy map' ($freshText -notmatch 'VIEWER_USER_DATA')
Assert 'its cache folder is Cache' ($made.Cache -eq (Join-Path $fresh 'Cache'))
Assert 'its settings folder is Settings' ($made.Settings -eq (Join-Path $fresh 'Settings'))
Assert 'its viewer folder is Settings\Viewer' ($made.Viewer -eq (Join-Path $fresh 'Settings/Viewer'))
$freshScope = [Dqix.Working.DqixWorkspaceContract]::RomScope($made, $sha64)
Assert 'its ROM scope is Roms\<sha16>' ($freshScope -eq (Join-Path $fresh ('Roms/' + $sha16)))
$decoded = [Dqix.Working.DqixWorkspaceContract]::Decoded($made, $sha64, 'Textures')
Assert 'its decoded textures are under the scope' ($decoded -eq (Join-Path $freshScope 'Decoded/Textures'))
$generation = [Dqix.Working.DqixWorkspaceContract]::Generation($made, $sha64, 'b-0123456789ab')
Assert 'a generation sits under the scope' ($generation -eq (Join-Path $freshScope 'b-0123456789ab'))

# ---- 5. What the contract refuses ----
$missing = Refused { [Dqix.Working.DqixWorkspaceContract]::Inspect((Join-Path $run 'no-such-workspace')) }
Assert 'a missing workspace is refused by name' ($missing -match 'not there')
$short = Refused { [Dqix.Working.DqixWorkspaceContract]::RomScope($made, $sha16) }
Assert 'a shortened ROM hash is refused' ($short -match '64')
$escape = Refused { [Dqix.Working.DqixWorkspaceContract]::Under($made, '../outside.txt') }
Assert 'a path that leaves the workspace is refused' ($escape -match 'leaves the workspace')
Assert 'a path inside the workspace is accepted' (([Dqix.Working.DqixWorkspaceContract]::Under($made, 'Exports/a.png')) -eq (Join-Path $fresh 'Exports/a.png'))
Assert 'a path outside is not inside' (-not [Dqix.Working.DqixWorkspaceContract]::Inside($made, (Join-Path $run 'outside.txt')))

$badSchema = Join-Path $run 'bad-schema'
New-Item -ItemType Directory -Path $badSchema -Force | Out-Null
Set-Content -LiteralPath (Join-Path $badSchema 'workspace.json') -Value '{"SchemaVersion":2,"Kind":"dqix-workspace","Folders":{}}' -Encoding ASCII
$schemaMessage = Refused { [Dqix.Working.DqixWorkspaceContract]::Inspect($badSchema) }
Assert 'an unknown schema is refused, not guessed' ($schemaMessage -match 'schema 2')

$badMap = Join-Path $run 'bad-map'
New-Item -ItemType Directory -Path $badMap -Force | Out-Null
Set-Content -LiteralPath (Join-Path $badMap 'workspace.json') -Value '{"SchemaVersion":1,"Kind":"dqix-workspace","Layout":"adopted-in-place","Folders":{"Viewer":"../escape"}}' -Encoding ASCII
$mapMessage = Refused { [Dqix.Working.DqixWorkspaceContract]::Inspect($badMap) }
Assert 'a folder outside the workspace is refused' ($mapMessage -match 'not a folder of this workspace')

$names = @{}
for ($i = 0; $i -lt 50; $i++) { $names[[Dqix.Working.DqixWorkspaceContract]::NewGenerationName()] = 1 }
$sample = [Dqix.Working.DqixWorkspaceContract]::NewGenerationName()
Assert '50 generation names are all different' ($names.Count -eq 50)
Assert 'a generation name is b- and twelve hex characters' ($sample -match '^b-[a-f0-9]{12}$')

# ---- 6. The real prepared workspace, read only ----
Assert 'the real prepared workspace is there' (Test-Path -LiteralPath $WorkspacePath)
$realBefore = @(Get-ChildItem -LiteralPath $WorkspacePath -Force | ForEach-Object { $_.Name } | Sort-Object)
$real = [Dqix.Working.DqixWorkspaceContract]::Inspect($WorkspacePath)
$realAfter = @(Get-ChildItem -LiteralPath $WorkspacePath -Force | ForEach-Object { $_.Name } | Sort-Object)
Assert 'the real workspace is read without a contract file' (($real.Layout -eq 'legacy') -or (Test-Path -LiteralPath (Join-Path $WorkspacePath 'workspace.json')))
Assert 'reading the real workspace adds nothing' (($realAfter -join '|') -eq ($realBefore -join '|'))
Assert 'its cache folder is there' ((Test-Path -LiteralPath $real.Cache) -and ($real.Cache -eq (Join-Path $WorkspacePath 'startup-cache')))
Assert 'its settings folder is there' ((Test-Path -LiteralPath $real.Settings) -and ($real.Settings -eq (Join-Path $WorkspacePath 'preferences')))
Assert 'its viewer folder is there' ((Test-Path -LiteralPath $real.Viewer) -and ($real.Viewer -eq (Join-Path $WorkspacePath 'VIEWER_USER_DATA')))
$realIdentity = Get-Content -LiteralPath (Join-Path $WorkspacePath ($sha16 + '/rom-identity.json')) -Raw | ConvertFrom-Json
Assert 'the ROM scope hash is the one the identity file records' (($realIdentity.RomSHA256 -eq $sha64) -and ($sha64.Substring(0, 16) -eq $sha16))
$realScope = [Dqix.Working.DqixWorkspaceContract]::RomScope($real, $realIdentity.RomSHA256)
Assert 'its ROM scope resolves to the hash folder' ($realScope -eq (Join-Path $WorkspacePath $sha16))
$realBuilds = [Dqix.Working.DqixWorkspaceContract]::ExistingBuilds($real, $realIdentity.RomSHA256)
Assert 'it finds the prepared generation' ($realBuilds.Count -ge 1)
$foundCheckpoint = $null
foreach ($candidate in $realBuilds) {
    $file = Join-Path $candidate 'checkpoint/viewer-checkpoint.json'
    if (Test-Path -LiteralPath $file) { $foundCheckpoint = $file; break }
}
Assert 'the prepared generation holds its checkpoint' ($null -ne $foundCheckpoint)
$realCheckpoint = Get-Content -LiteralPath $foundCheckpoint -Raw | ConvertFrom-Json
Assert 'the checkpoint still names that same generation' ($realCheckpoint.DataWorkspace -eq (Split-Path -Parent (Split-Path -Parent $foundCheckpoint)))
Assert 'the checkpoint is still a validated one' ($realCheckpoint.Status -eq 'validated')

Write-Host ''
Write-Host ("PASS: {0} workspace contract checks. Evidence: {1}" -f $script:checks, $run)
exit 0
