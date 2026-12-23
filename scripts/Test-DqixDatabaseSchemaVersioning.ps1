# Database schema versioning, migration and recovery proofs.
# ROM-free: synthetic metadata fixtures prove legacy readability, schema-2 manifests, application
# version independence, incompatible-schema refusal, v1 -> v2 migration, interrupted-migration
# rollback and v2 pointer discovery. The real ws-a2 workspace is read only and never modified;
# its metadata is copied to a scratch folder before the migration copy test.
param(
    [string]$App = (Join-Path $PSScriptRoot '..\src\DqixDesktop\bin\Release\net10.0-windows\win-x64\DQIXAssetExplorer.dll'),
    [string]$Dotnet = (Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe'),
    [string]$WsA2Root = (Join-Path $env:TEMP 'v1-acceptance\ws-a2')
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $Dotnet)) { $Dotnet = 'dotnet' }
$hasApp = Test-Path -LiteralPath $App -PathType Leaf
$script:checks = 0
function Assert([string]$Name, [bool]$Ok, [string]$Detail) {
    if (-not $Ok) { throw "FAIL: $Name $Detail" }
    $script:checks++
    Write-Host "PASS: $Name"
}
function Write-Utf8([string]$Path, [string]$Text) {
    $directory = [IO.Path]::GetDirectoryName($Path)
    if ($directory) { [void][IO.Directory]::CreateDirectory($directory) }
    [IO.File]::WriteAllText($Path, $Text, (New-Object Text.UTF8Encoding($false)))
}
function Hash([string]$Path) {
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash
}
function Snapshot([string]$Root) {
    if (!(Test-Path -LiteralPath $Root -PathType Container)) { return '' }
    return (@(Get-ChildItem -LiteralPath $Root -Recurse -File -Force | Sort-Object FullName | ForEach-Object {
        '{0}|{1}|{2}' -f $_.FullName.Substring($Root.Length).TrimStart('\'), $_.Length, (Hash $_.FullName)
    }) -join "`n")
}
function Invoke-Cli([string[]]$Arguments) {
    $all = @($App) + @($Arguments)
    $quoted = @($all | ForEach-Object { if ([string]$_ -match '[\s"]') { '"' + ([string]$_ -replace '"', '\"') + '"' } else { [string]$_ } })
    $start = New-Object Diagnostics.ProcessStartInfo
    $start.FileName = $Dotnet
    $start.Arguments = ($quoted -join ' ')
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $process = New-Object Diagnostics.Process
    $process.StartInfo = $start
    [void]$process.Start()
    $stdout = $process.StandardOutput.ReadToEnd()
    $stderr = $process.StandardError.ReadToEnd()
    $process.WaitForExit()
    $code = $process.ExitCode
    $process.Dispose()
    return [pscustomobject]@{ ExitCode = $code; Text = (($stdout + "`n" + $stderr).Trim()) }
}
function New-Fixture([string]$Run, [string]$Name, [string]$RomSHA256) {
    $root = Join-Path $Run $Name
    $scope = Join-Path $root $RomSHA256.Substring(0, 16)
    $build = Join-Path $scope 'b-testbuild'
    $manifests = Join-Path $build 'manifests'
    $checkpoint = Join-Path $build 'checkpoint\viewer-checkpoint.json'
    [void][IO.Directory]::CreateDirectory($manifests)
    [void][IO.Directory]::CreateDirectory((Join-Path $build 'checkpoint'))
    Write-Utf8 (Join-Path $manifests 'assets.csv') ("AssetId,SourceTexture,PixelHash,Path,Category,Width,Height,OccurrenceCount`r`nAsset:schema,Synthetic,deadbeef,synthetic.png,test,1,1,0`r`n")
    $assetsHash = Hash (Join-Path $manifests 'assets.csv')
    Write-Utf8 (Join-Path $build 'UNPACKED\keep.txt') 'synthetic stage output'
    $checkpointData = [ordered]@{
        SchemaVersion = 1; Status = 'validated'; ArtifactValidated = $true; PublicationPerformed = $false
        DataWorkspace = $build; ManifestDirectory = $manifests; RomSHA256 = $RomSHA256
        CanonicalAssets = 1; Occurrences = 0
        Inputs = [ordered]@{ 'assets.csv' = $assetsHash }
        Manifests = @([ordered]@{ Name = 'assets.csv'; SHA256 = $assetsHash })
    }
    Write-Utf8 $checkpoint ($checkpointData | ConvertTo-Json -Depth 10)
    $checkpointHash = Hash $checkpoint
    $pointerData = [ordered]@{
        SchemaVersion = 1; Kind = 'dqix-prepared-workspace'; RomSHA256 = $RomSHA256; Fingerprint = 'synthetic-schema-fingerprint'
        DataWorkspace = $build; Checkpoint = $checkpoint; CheckpointSHA256 = $checkpointHash
    }
    Write-Utf8 (Join-Path $scope 'prepared-workspace.json') ($pointerData | ConvertTo-Json -Depth 6)
    return [pscustomobject]@{ Root = $root; Scope = $scope; Build = $build; Manifests = $manifests; Checkpoint = $checkpoint; RomSHA256 = $RomSHA256; Pointer = (Join-Path $scope 'prepared-workspace.json') }
}
function Assert-NoMigrationResidue([string]$Scope) {
    $residue = @(Get-ChildItem -LiteralPath $Scope -Recurse -File -Force | Where-Object {
        $_.Name -match 'database-migration-journal\.json$|database-backup-|\.tmp-'
    })
    Assert 'no migration journal, backup or temp residue' ($residue.Count -eq 0) (($residue | ForEach-Object FullName) -join ', ')
}

$run = Join-Path (Join-Path $env:TEMP 'dqix-db-versioning') ([Guid]::NewGuid().ToString('N').Substring(0, 8))
[void][IO.Directory]::CreateDirectory($run)
$romA = 'a' * 64
$romB = 'b' * 64
try {
    . "$PSScriptRoot\DqixWorkspace.ps1"
    . "$PSScriptRoot\DqixPreparationStages.ps1"
    if (!('DqixDatabaseSchema' -as [type])) {
        Add-Type -Path (Join-Path $PSScriptRoot '..\src\DqixDesktop\Data\DqixDatabaseSchema.cs') -ReferencedAssemblies System.Web.Extensions, System.Core
    }

    # A. Application-only classification: the schema helper is not a stage dependency, so editing it
    # cannot change data fingerprints or stage keys.
    $identity = Get-DqixPreparationIdentity -Root (Split-Path -Parent $PSScriptRoot) -RomSHA256 $romA
    Assert 'schema helper is application-only' ($identity.ApplicationFiles -ccontains 'DqixDatabaseSchema.cs') 'missing from application list'
    Assert 'schema helper is not a data file' ($identity.DataFiles -cnotcontains 'DqixDatabaseSchema.cs') 'listed as data dependency'
    $stageDependencyNames = @($identity.StageDependencies.Keys | ForEach-Object { @($identity.StageDependencies[$_] | ForEach-Object { $_.Path }) })
    Assert 'schema helper is in no stage dependency list' ($stageDependencyNames -cnotcontains 'DqixDatabaseSchema.cs') 'found in a stage dependency list'

    # B. Legacy database: readable without a manifest, and checking writes nothing.
    $legacy = New-Fixture $run 'legacy' $romA
    $scopeBefore = Snapshot $legacy.Scope
    $legacyCheck = [DqixDatabaseSchema]::Check($legacy.Build)
    Assert 'legacy database is readable schema 1' ($legacyCheck.Usable -and $legacyCheck.State -eq 'legacy' -and $legacyCheck.SchemaVersion -eq 1) ("state=$($legacyCheck.State) schema=$($legacyCheck.SchemaVersion)")
    Assert 'legacy check creates no manifest and writes nothing' ((Snapshot $legacy.Scope) -ceq $scopeBefore -and !(Test-Path -LiteralPath (Join-Path $legacy.Build 'prepared-database.json'))) 'legacy check wrote files'
    $readLegacy = Read-DqixPreparedWorkspace $legacy.Scope $romA
    Assert 'legacy pointer still resolves' ((Test-Path -LiteralPath $readLegacy.Checkpoint) -and $readLegacy.DataWorkspace -eq $legacy.Build) 'legacy pointer did not resolve'

    # C. Explicit schema manifest: app version changes do not invalidate compatibility.
    $manifestPath = [DqixDatabaseSchema]::WriteManifest($legacy.Build, $romA, 'synthetic-fingerprint', 'b-testbuild', '1.0.0', 0)
    $current = [DqixDatabaseSchema]::Check($legacy.Build)
    Assert 'manifest records current schema 2' ($current.Usable -and $current.State -eq 'current' -and $current.SchemaVersion -eq 2) ("state=$($current.State) schema=$($current.SchemaVersion)")
    $manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
    Assert 'manifest separates application and database versions' ($manifest.Kind -eq 'dqix-prepared-database' -and $manifest.SchemaVersion -eq 2 -and $manifest.ApplicationVersion -eq '1.0.0' -and $manifest.RomSHA256 -eq $romA) 'manifest fields differ'
    $manifest.ApplicationVersion = '9.9.9'
    Write-Utf8 $manifestPath ($manifest | ConvertTo-Json -Depth 6)
    $afterAppUpdate = [DqixDatabaseSchema]::Check($legacy.Build, $romA)
    Assert 'new application version keeps database current' ($afterAppUpdate.Usable -and $afterAppUpdate.State -eq 'current' -and $afterAppUpdate.ApplicationVersion -eq '9.9.9') ("state=$($afterAppUpdate.State)")

    # D. Incompatible schema fails safely and explains why; no bytes change.
    $incompatible = New-Fixture $run 'incompatible' $romA
    $badManifest = [ordered]@{ Kind = 'dqix-prepared-database'; SchemaVersion = 3; MinimumReaderVersion = 3; RomSHA256 = $romA; ApplicationVersion = '9.9.9' }
    Write-Utf8 (Join-Path $incompatible.Build 'prepared-database.json') ($badManifest | ConvertTo-Json -Depth 4)
    $beforeBad = Snapshot $incompatible.Scope
    $badCheck = [DqixDatabaseSchema]::Check($incompatible.Build, $romA)
    Assert 'newer schema is incompatible' ((-not $badCheck.Usable) -and $badCheck.State -eq 'incompatible' -and $badCheck.Reason -match 'schema version 3') ("state=$($badCheck.State) reason=$($badCheck.Reason)")
    $refused = $false
    try { $null = Read-DqixPreparedWorkspace $incompatible.Scope $romA } catch { $refused = $_.Exception.Message -match 'schema version 3' }
    Assert 'PowerShell startup refuses newer schema with reason' $refused 'no clear refusal'
    if ($hasApp) {
        $repair = Invoke-Cli @('-Repair', '-Workspace', $incompatible.Root)
        Assert 'C# discovery refuses incompatible schema' ($repair.ExitCode -ne 0 -and $repair.Text -match 'schema version 3') ("exit=$($repair.ExitCode) text=$($repair.Text)")
        $migrateBad = Invoke-Cli @('-MigrateDatabase', '-Scope', $incompatible.Scope)
        Assert 'migration refuses incompatible schema' ($migrateBad.ExitCode -ne 0 -and $migrateBad.Text -match 'schema version 3') ("exit=$($migrateBad.ExitCode) text=$($migrateBad.Text)")
    }
    Assert 'incompatible refusal writes nothing' ((Snapshot $incompatible.Scope) -ceq $beforeBad) 'incompatible refusal changed bytes'

    # E. Migration 1 -> 2: plan, migrate, preserve checkpoint/stage outputs, read through v2 pointer.
    if ($hasApp) {
        $mig = New-Fixture $run 'migrate' $romB
        $checkpointHash = Hash $mig.Checkpoint
        $stageHash = Hash (Join-Path $mig.Build 'UNPACKED\keep.txt')
        $plan = Invoke-Cli @('-MigrateDatabase', '-Scope', $mig.Scope, '-Plan')
        Assert 'migration plan exits 0 and names schema 2' ($plan.ExitCode -eq 0 -and $plan.Text -match 'migrate to schema 2') ("exit=$($plan.ExitCode) text=$($plan.Text)")
        Assert 'migration plan creates no manifest' (!(Test-Path -LiteralPath (Join-Path $mig.Build 'prepared-database.json'))) 'plan wrote manifest'
        $migrated = Invoke-Cli @('-MigrateDatabase', '-Scope', $mig.Scope)
        Assert 'migration exits 0 and reports schema 1 -> 2' ($migrated.ExitCode -eq 0 -and $migrated.Text -match 'schema 1 -> 2' -and $migrated.Text -match 'Pointer schema: 2') ("exit=$($migrated.ExitCode) text=$($migrated.Text)")
        $pointerAfter = Get-Content -LiteralPath $mig.Pointer -Raw -Encoding UTF8 | ConvertFrom-Json
        $manifestAfter = Get-Content -LiteralPath (Join-Path $mig.Build 'prepared-database.json') -Raw -Encoding UTF8 | ConvertFrom-Json
        Assert 'pointer upgraded to schema 2 relative paths' ($pointerAfter.SchemaVersion -eq 2 -and $pointerAfter.DataWorkspaceRelative -eq 'b-testbuild' -and $pointerAfter.CheckpointRelative -eq 'checkpoint\viewer-checkpoint.json' -and !$pointerAfter.PSObject.Properties['DataWorkspace'] -and !$pointerAfter.PSObject.Properties['Checkpoint']) 'pointer fields differ'
        Assert 'manifest upgraded with legacy origin' ($manifestAfter.SchemaVersion -eq 2 -and $manifestAfter.MigratedFrom -eq 1 -and $manifestAfter.Kind -eq 'dqix-prepared-database' -and $manifestAfter.RomSHA256 -eq $romB) 'manifest fields differ'
        Assert 'checkpoint bytes are preserved' ((Hash $mig.Checkpoint) -eq $checkpointHash) 'checkpoint changed'
        Assert 'stage output bytes are preserved' ((Hash (Join-Path $mig.Build 'UNPACKED\keep.txt')) -eq $stageHash) 'stage output changed'
        Assert-NoMigrationResidue $mig.Scope
        $postCheck = [DqixDatabaseSchema]::Check($mig.Build, $romB)
        Assert 'migrated database is current schema 2' ($postCheck.Usable -and $postCheck.State -eq 'current' -and $postCheck.SchemaVersion -eq 2) ("state=$($postCheck.State)")
        $readV2 = Read-DqixPreparedWorkspace $mig.Scope $romB
        Assert 'v2 pointer resolves through PowerShell reader' ((Test-Path -LiteralPath $readV2.Checkpoint) -and $readV2.DataWorkspace -eq $mig.Build -and $readV2.Checkpoint -eq $mig.Checkpoint) 'v2 pointer did not resolve'
        $repairV2 = Invoke-Cli @('-Repair', '-Workspace', $mig.Root)
        Assert 'C# locator reads v2 pointer and current manifest' ($repairV2.ExitCode -eq 0 -and $repairV2.Text -match 'Repair state: current') ("exit=$($repairV2.ExitCode) text=$($repairV2.Text)")
        $currentSnapshot = Snapshot $mig.Scope
        $planCurrent = Invoke-Cli @('-MigrateDatabase', '-Scope', $mig.Scope, '-Plan')
        Assert 'migration plan on a current database reports none and changes nothing' ($planCurrent.ExitCode -eq 0 -and $planCurrent.Text -match 'migration plan: none' -and (Snapshot $mig.Scope) -ceq $currentSnapshot) ("exit=$($planCurrent.ExitCode) text=$($planCurrent.Text)")
        $repeatMigrate = Invoke-Cli @('-MigrateDatabase', '-Scope', $mig.Scope)
        Assert 'repeated migration is a stable no-op' ($repeatMigrate.ExitCode -eq 0 -and $repeatMigrate.Text -match 'Database migration: none' -and (Snapshot $mig.Scope) -ceq $currentSnapshot) ("exit=$($repeatMigrate.ExitCode) text=$($repeatMigrate.Text)")

        # F. Interrupted migration: journal + backup restore the previous pointer and remove partial state.
        $interrupted = New-Fixture $run 'interrupted' $romB
        $originalPointerBytes = [IO.File]::ReadAllBytes($interrupted.Pointer)
        $backupPath = $interrupted.Pointer + '.database-backup-test'
        [IO.File]::WriteAllBytes($backupPath, $originalPointerBytes)
        Write-Utf8 (Join-Path $interrupted.Build 'prepared-database.json') ([ordered]@{ Kind = 'dqix-prepared-database'; SchemaVersion = 2; MinimumReaderVersion = 1; RomSHA256 = $romB; ApplicationVersion = '1.0.0' } | ConvertTo-Json)
        $journal = [ordered]@{
            Kind = 'dqix-database-migration'; SchemaVersion = 1; TransactionId = 'test'; TargetSchemaVersion = 2
            PointerName = 'prepared-workspace.json'; PointerChanged = $true; PointerBackup = 'prepared-workspace.json.database-backup-test'
            ManifestName = 'prepared-database.json'; ManifestExisted = $false; ManifestBackup = ''; Build = 'b-testbuild'
        }
        Write-Utf8 (Join-Path $interrupted.Scope 'database-migration-journal.json') ($journal | ConvertTo-Json -Depth 4)
        Write-Utf8 $interrupted.Pointer '{ incomplete pointer after crash'
        $interruptedCheck = [DqixDatabaseSchema]::Check($interrupted.Build, $romB)
        Assert 'interrupted migration is refused, not opened' ((-not $interruptedCheck.Usable) -and $interruptedCheck.State -eq 'migration-interrupted') ("state=$($interruptedCheck.State)")
        $repairInterrupted = Invoke-Cli @('-Repair', '-Workspace', $interrupted.Root)
        Assert 'C# startup repair refuses an interrupted migration' ($repairInterrupted.ExitCode -ne 0 -and $repairInterrupted.Text -match 'migration was interrupted' -and $repairInterrupted.Text -match '-MigrateDatabase -Recover') ("exit=$($repairInterrupted.ExitCode) text=$($repairInterrupted.Text)")
        $migrateInterrupted = Invoke-Cli @('-MigrateDatabase', '-Scope', $interrupted.Scope)
        Assert 'next migration attempt explains the interrupted recovery' ($migrateInterrupted.ExitCode -ne 0 -and $migrateInterrupted.Text -match 'migration was interrupted' -and $migrateInterrupted.Text -match '-MigrateDatabase -Recover') ("exit=$($migrateInterrupted.ExitCode) text=$($migrateInterrupted.Text)")
        $recovered = Invoke-Cli @('-MigrateDatabase', '-Recover', '-Scope', $interrupted.Scope)
        Assert 'recovery exits 0 and reports rollback' ($recovered.ExitCode -eq 0 -and $recovered.Text -match 'recovered') ("exit=$($recovered.ExitCode) text=$($recovered.Text)")
        Assert 'recovery restores the previous pointer byte for byte' ([Convert]::ToBase64String([IO.File]::ReadAllBytes($interrupted.Pointer)) -eq [Convert]::ToBase64String($originalPointerBytes)) 'pointer bytes differ after recovery'
        Assert 'recovery removes the uncommitted manifest' (!(Test-Path -LiteralPath (Join-Path $interrupted.Build 'prepared-database.json'))) 'manifest survived recovery'
        Assert-NoMigrationResidue $interrupted.Scope
        $recoveredSnapshot = Snapshot $interrupted.Scope
        $repeatRecover1 = Invoke-Cli @('-MigrateDatabase', '-Recover', '-Scope', $interrupted.Scope)
        $repeatRecover2 = Invoke-Cli @('-MigrateDatabase', '-Recover', '-Scope', $interrupted.Scope)
        Assert 'repeated recovery reports no interrupted migration' ($repeatRecover1.ExitCode -eq 0 -and $repeatRecover2.ExitCode -eq 0 -and $repeatRecover1.Text -match 'Database migration: none' -and $repeatRecover2.Text -match 'Database migration: none') ("first=$($repeatRecover1.Text) second=$($repeatRecover2.Text)")
        Assert 'repeated recovery is stable and changes nothing' ($repeatRecover1.Text -ceq $repeatRecover2.Text -and (Snapshot $interrupted.Scope) -ceq $recoveredSnapshot) 'repeated recovery changed files or reported differently'
        $afterRecover = [DqixDatabaseSchema]::Check($interrupted.Build, $romB)
        Assert 'recovered legacy database is usable again' ($afterRecover.Usable -and $afterRecover.State -eq 'legacy') ("state=$($afterRecover.State)")
        $retry = Invoke-Cli @('-MigrateDatabase', '-Scope', $interrupted.Scope)
        Assert 'migration succeeds after recovery' ($retry.ExitCode -eq 0 -and $retry.Text -match 'schema 1 -> 2') ("exit=$($retry.ExitCode) text=$($retry.Text)")
        $afterRetrySnapshot = Snapshot $interrupted.Scope
        $repeatAfterRecovery = Invoke-Cli @('-MigrateDatabase', '-Scope', $interrupted.Scope)
        Assert 'migration after recovery is repeatable and stable' ($repeatAfterRecovery.ExitCode -eq 0 -and $repeatAfterRecovery.Text -match 'Database migration: none' -and (Snapshot $interrupted.Scope) -ceq $afterRetrySnapshot) ("exit=$($repeatAfterRecovery.ExitCode) text=$($repeatAfterRecovery.Text)")
    } else {
        Write-Host 'SKIP: C# CLI migration/recovery checks (application build not present)'
    }

    # G. Real ws-a2 evidence: read-only check, then migrate a scratch copy of its metadata.
    if (Test-Path -LiteralPath $WsA2Root -PathType Container) {
        $realScope = Join-Path $WsA2Root 'a5bbe96f69256d97'
        $realBuild = Join-Path $realScope 'b-0cf8eb52468f'
        if ((Test-Path -LiteralPath (Join-Path $realScope 'prepared-workspace.json')) -and (Test-Path -LiteralPath $realBuild -PathType Container)) {
            $realPointerHash = Hash (Join-Path $realScope 'prepared-workspace.json')
            $realCheckpointHash = Hash (Join-Path $realBuild 'checkpoint\viewer-checkpoint.json')
            $realCheck = [DqixDatabaseSchema]::Check($realBuild)
            Assert 'real ws-a2 database is readable and compatible' ($realCheck.Usable -and $realCheck.State -in @('legacy', 'current')) ("state=$($realCheck.State) reason=$($realCheck.Reason)")
            Assert 'read-only ws-a2 check changes no bytes' ((Hash (Join-Path $realScope 'prepared-workspace.json')) -eq $realPointerHash -and (Hash (Join-Path $realBuild 'checkpoint\viewer-checkpoint.json')) -eq $realCheckpointHash -and !(Test-Path -LiteralPath (Join-Path $realBuild 'prepared-database.json'))) 'ws-a2 changed during read-only check'

            $copyRoot = Join-Path $run 'ws-a2-copy'
            $copyScope = Join-Path $copyRoot 'a5bbe96f69256d97'
            $copyBuild = Join-Path $copyScope 'b-0cf8eb52468f'
            [void][IO.Directory]::CreateDirectory((Join-Path $copyBuild 'checkpoint'))
            [void][IO.Directory]::CreateDirectory((Join-Path $copyBuild 'TEXTURE_LIBRARY'))
            Copy-Item -LiteralPath (Join-Path $realScope 'prepared-workspace.json') -Destination (Join-Path $copyScope 'prepared-workspace.json')
            Copy-Item -LiteralPath (Join-Path $realScope 'rom-identity.json') -Destination (Join-Path $copyScope 'rom-identity.json')
            Copy-Item -LiteralPath (Join-Path $realBuild 'checkpoint\viewer-checkpoint.json') -Destination (Join-Path $copyBuild 'checkpoint\viewer-checkpoint.json')
            Copy-Item -LiteralPath (Join-Path $realBuild 'preparation-identity.json') -Destination (Join-Path $copyBuild 'preparation-identity.json')
            $preservedReceipts = @()
            foreach ($receiptName in @('stage-checkpoint.json', 'stage-maps.json', 'stage-recovery.json', 'stage-fonts.json')) {
                $receiptSource = Join-Path $realBuild $receiptName
                if (Test-Path -LiteralPath $receiptSource -PathType Leaf) {
                    Copy-Item -LiteralPath $receiptSource -Destination (Join-Path $copyBuild $receiptName)
                    $preservedReceipts += $receiptName
                }
            }
            $copyPointer = Join-Path $copyScope 'prepared-workspace.json'
            $pointerJson = Get-Content -LiteralPath $copyPointer -Raw -Encoding UTF8 | ConvertFrom-Json
            $pointerJson.DataWorkspace = $copyBuild
            $pointerJson.Checkpoint = Join-Path $copyBuild 'checkpoint\viewer-checkpoint.json'
            $copyCheckpoint = $pointerJson.Checkpoint
            $checkpointJson = Get-Content -LiteralPath $copyCheckpoint -Raw -Encoding UTF8 | ConvertFrom-Json
            $checkpointJson.DataWorkspace = $copyBuild
            $checkpointJson.ManifestDirectory = Join-Path $copyBuild 'TEXTURE_LIBRARY'
            Write-Utf8 $copyCheckpoint ($checkpointJson | ConvertTo-Json -Depth 12)
            $pointerJson.CheckpointSHA256 = Hash $copyCheckpoint
            Write-Utf8 $copyPointer ($pointerJson | ConvertTo-Json -Depth 6)
            $copyBeforeMap = @{}
            foreach ($line in @((Snapshot $copyScope) -split "`n")) {
                if (-not $line) { continue }
                $parts = $line -split '\|', 3
                $copyBeforeMap[$parts[0]] = $line
            }
            if ($hasApp) {
                $copyMigrate = Invoke-Cli @('-MigrateDatabase', '-Scope', $copyScope)
                Assert 'scratch copy of real ws-a2 migrates to schema 2' ($copyMigrate.ExitCode -eq 0 -and $copyMigrate.Text -match 'schema 1 -> 2') ("exit=$($copyMigrate.ExitCode) text=$($copyMigrate.Text)")
                $copyPointerAfter = Get-Content -LiteralPath $copyPointer -Raw -Encoding UTF8 | ConvertFrom-Json
                $copyManifest = Get-Content -LiteralPath (Join-Path $copyBuild 'prepared-database.json') -Raw -Encoding UTF8 | ConvertFrom-Json
                Assert 'scratch ws-a2 pointer is portable schema 2' ($copyPointerAfter.SchemaVersion -eq 2 -and $copyPointerAfter.DataWorkspaceRelative -eq 'b-0cf8eb52468f' -and $copyPointerAfter.CheckpointRelative -eq 'checkpoint\viewer-checkpoint.json') 'scratch pointer fields differ'
                Assert 'scratch ws-a2 manifest records schema 2 and legacy origin' ($copyManifest.SchemaVersion -eq 2 -and $copyManifest.MigratedFrom -eq 1 -and $copyManifest.RomSHA256 -eq 'a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32') 'scratch manifest fields differ'
                $copyRead = Read-DqixPreparedWorkspace $copyScope 'a5bbe96f69256d973c145d92e69bb8813b6f07edf28abfd9d69b9c2c75599b32'
                Assert 'scratch ws-a2 reads through migrated v2 pointer' ($copyRead.DataWorkspace -eq $copyBuild -and (Test-Path -LiteralPath $copyRead.Checkpoint)) 'scratch read failed'
                $copyAfterMap = @{}
                foreach ($line in @((Snapshot $copyScope) -split "`n")) {
                    if (-not $line) { continue }
                    $parts = $line -split '\|', 3
                    $copyAfterMap[$parts[0]] = $line
                }
                $changedPreserved = @($copyBeforeMap.Keys | Where-Object {
                    $_ -ne 'prepared-workspace.json' -and $_ -notmatch '(^|\\)prepared-database\.json$' -and
                    (-not $copyAfterMap.ContainsKey($_) -or $copyAfterMap[$_] -cne $copyBeforeMap[$_])
                })
                Assert 'scratch ws-a2 existing records and files are preserved' ($preservedReceipts.Count -ge 3 -and $changedPreserved.Count -eq 0 -and (Test-Path -LiteralPath (Join-Path $copyBuild 'prepared-database.json'))) (($preservedReceipts -join ', ') + ' changed=' + ($changedPreserved -join ', '))
                Assert-NoMigrationResidue $copyScope
            } else {
                Write-Host 'SKIP: C# migration of ws-a2 scratch copy (application build not present)'
            }
            Assert 'original ws-a2 is unchanged after scratch migration' ((Hash (Join-Path $realScope 'prepared-workspace.json')) -eq $realPointerHash -and (Hash (Join-Path $realBuild 'checkpoint\viewer-checkpoint.json')) -eq $realCheckpointHash -and !(Test-Path -LiteralPath (Join-Path $realBuild 'prepared-database.json'))) 'ws-a2 changed'
        } else {
            Write-Host "SKIP: ws-a2 prepared scope not found under $WsA2Root"
        }
    } else {
        Write-Host "SKIP: ws-a2 root not found at $WsA2Root"
    }

    # H. Tampered journal paths: every journal path used by RollBack is containment-checked before
    # any restore or delete. A field that escapes the scope must refuse the operation and leave
    # both the outside target and the scope state unchanged.
    $tamperSpecs = @(
        [pscustomobject]@{ Name = 'tampered-pointer-name'; Field = 'PointerName'; Escape = '..\outside\prepared-workspace.json'; OutsideFile = 'prepared-workspace.json'; ManifestExisted = $false },
        [pscustomobject]@{ Name = 'tampered-pointer-backup'; Field = 'PointerBackup'; Escape = '..\outside\tampered-pointer-backup.bin'; OutsideFile = 'tampered-pointer-backup.bin'; ManifestExisted = $false },
        [pscustomobject]@{ Name = 'tampered-manifest-backup'; Field = 'ManifestBackup'; Escape = '..\outside\tampered-manifest-backup.json'; OutsideFile = 'tampered-manifest-backup.json'; ManifestExisted = $true },
        [pscustomobject]@{ Name = 'tampered-manifest-name'; Field = 'ManifestName'; Escape = '..\outside\prepared-database.json'; OutsideFile = 'prepared-database.json'; ManifestExisted = $false }
    )
    foreach ($spec in $tamperSpecs) {
        $tampered = New-Fixture $run $spec.Name $romA
        $outside = Join-Path $tampered.Root 'outside'
        [void][IO.Directory]::CreateDirectory($outside)
        $outsideFile = Join-Path $outside $spec.OutsideFile
        Write-Utf8 $outsideFile ("outside sentinel for " + $spec.Field)
        $outsideHash = Hash $outsideFile
        $backupPath = $tampered.Pointer + '.database-backup-test'
        [IO.File]::WriteAllBytes($backupPath, [IO.File]::ReadAllBytes($tampered.Pointer))
        if ($spec.ManifestExisted) {
            Write-Utf8 (Join-Path $tampered.Build 'prepared-database.json') ([ordered]@{ Kind = 'dqix-prepared-database'; SchemaVersion = 2; MinimumReaderVersion = 1; RomSHA256 = $romA; ApplicationVersion = '1.0.0' } | ConvertTo-Json)
        }
        $tamperJournal = [ordered]@{
            Kind = 'dqix-database-migration'; SchemaVersion = 1; TransactionId = 'tamper'; TargetSchemaVersion = 2
            PointerName = 'prepared-workspace.json'; PointerChanged = $true; PointerBackup = 'prepared-workspace.json.database-backup-test'
            ManifestName = 'prepared-database.json'; ManifestExisted = $spec.ManifestExisted; ManifestBackup = ''; Build = 'b-testbuild'
        }
        $tamperJournal[$spec.Field] = $spec.Escape
        Write-Utf8 (Join-Path $tampered.Scope 'database-migration-journal.json') ($tamperJournal | ConvertTo-Json -Depth 4)
        Write-Utf8 $tampered.Pointer '{ incomplete pointer after crash'
        $scopeBefore = Snapshot $tampered.Scope
        $failed = $false
        $reason = ''
        try { $null = [DqixDatabaseSchema]::Recover($tampered.Scope, $tampered.Build) }
        catch { $failed = $true; $reason = $_.Exception.Message }
        Assert ("tampered " + $spec.Field + " journal is refused with a reason") ($failed -and $reason -match [regex]::Escape($spec.Field) -and $reason -match 'escape') ("failed=$failed reason=$reason")
        Assert ("tampered " + $spec.Field + " leaves outside files untouched") ((Test-Path -LiteralPath $outsideFile -PathType Leaf) -and (Hash $outsideFile) -eq $outsideHash) 'outside file changed'
        Assert ("tampered " + $spec.Field + " leaves scope state unchanged") ((Snapshot $tampered.Scope) -ceq $scopeBefore) 'scope changed before refusal'
    }

    Write-Host ''
    Write-Host ("PASS: {0} database schema/versioning checks. Evidence: {1}" -f $script:checks, $run)
    exit 0
} catch {
    Write-Host ("FAIL: {0}" -f $_.Exception.Message)
    Write-Host ("Evidence retained: {0}" -f $run)
    exit 1
}
