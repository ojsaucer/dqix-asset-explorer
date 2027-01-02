[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$RomPath,
    [string]$Workspace,
    [switch]$Force,
    [switch]$Plan,
    [hashtable]$ProgressState,
    [Threading.CancellationToken]$CancellationToken = [Threading.CancellationToken]::None
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\DqixWorkspace.ps1"
. "$PSScriptRoot\DqixPreparationStages.ps1"
$Workspace = (Resolve-DqixWorkspace $Workspace).Workspace
$RomPath = Get-DqixLocalPath $RomPath
$Workspace = Assert-DqixPreparationWorkspace $Workspace $RomPath
& "$PSScriptRoot\Verify-DqixDependencies.ps1" -Workspace (Split-Path -Parent $PSScriptRoot)
$CancellationToken.ThrowIfCancellationRequested()
if (!('DqixRomImport' -as [type])) { Add-Type -Path "$PSScriptRoot\..\src\DqixDesktop\Containers\DqixRomImport.cs" }
if (!('DqixDatabaseSchema' -as [type])) { Add-Type -Path "$PSScriptRoot\..\src\DqixDesktop\Data\DqixDatabaseSchema.cs" -ReferencedAssemblies System.Web.Extensions, System.Core }
$identity = [DqixRomImport]::Read($RomPath)
if (!$identity.Supported) { throw $identity.Reason }
$scope = [DqixRomImport]::ResolveWorkspace($identity, $Workspace)
# The build directory is named after the ROM only, the same rule the C# pipeline uses.
# A stage dependency change keeps this folder and reuses every stage whose own key did
# not move. -Force keeps an explicit fresh build with a random suffix.
$preparation = Get-DqixPreparationIdentity -Root (Split-Path -Parent $PSScriptRoot) -RomSHA256 $identity.SHA256
$fingerprint = $preparation.DataFingerprint
$applicationFingerprint = $preparation.ApplicationFingerprint
$script:DqixStageKeys = $preparation.StageKeys
$script:DqixStageDependencies = $preparation.StageDependencies
$script:DqixStageRegistry = $preparation.Registry
$script:DqixStageDonorRoots = $scope
$build = Get-DqixPreparationBuildName -RomSHA256 $identity.SHA256 -Force:$Force
$data = Get-DqixLocalPath (Join-Path $scope $build)
function Progress([string]$Text) {
    if ($ProgressState) { $ProgressState.Phase = $Text }
    Write-Host $Text
}
function Get-StageKey([string]$Name) {
    $keys = Get-Variable -Name DqixStageKeys -Scope Script -ErrorAction SilentlyContinue
    if ($null -eq $keys -or $null -eq $keys.Value -or !$keys.Value.Contains($Name)) { return $fingerprint }
    return $keys.Value[$Name]
}
function Get-StageDependencies([string]$Name) {
    $dependencies = Get-Variable -Name DqixStageDependencies -Scope Script -ErrorAction SilentlyContinue
    if ($null -eq $dependencies -or $null -eq $dependencies.Value -or !$dependencies.Value.Contains($Name)) { return @() }
    return @($dependencies.Value[$Name])
}
function Get-StageUpstream([string]$Name) {
    $registry = Get-Variable -Name DqixStageRegistry -Scope Script -ErrorAction SilentlyContinue
    if ($null -eq $registry -or $null -eq $registry.Value -or !$registry.Value.Contains($Name)) { return @() }
    return @($registry.Value[$Name].Upstream)
}
# A verified stage output from any other build of the same ROM may be reused when
# its declared dependency key is identical. Identity fields are checked before the
# copy; the copied bytes are then verified against the donor receipt, and outputs
# that record the donor's own location are refused because paths must stay bound
# to the active data root.
function Find-StageDonor([string]$Name, [string]$Directory, [string]$Key) {
    $roots = Get-Variable -Name DqixStageDonorRoots -Scope Script -ErrorAction SilentlyContinue
    if ($null -eq $roots -or [string]::IsNullOrWhiteSpace([string]$roots.Value)) { return $null }
    $candidates = New-Object 'System.Collections.Generic.List[string]'
    foreach ($buildDirectory in @(Get-ChildItem -LiteralPath $roots.Value -Directory -Force -ErrorAction SilentlyContinue)) {
        if ($buildDirectory.Name -notlike 'b-*') { continue }
        if ($buildDirectory.FullName.TrimEnd('\') -ieq $data.TrimEnd('\')) { continue }
        $candidate = Join-Path $buildDirectory.FullName ('stage-' + $Name + '.json')
        if (Test-Path -LiteralPath $candidate -PathType Leaf) { $candidates.Add($candidate) }
    }
    $ordered = @($candidates | ForEach-Object { [pscustomobject]@{ Path = $_; Stamp = [IO.File]::GetLastWriteTimeUtc($_) } } |
        Sort-Object -Property Stamp -Descending | ForEach-Object { $_.Path })
    foreach ($candidate in $ordered) {
        try { $receipt = Get-Content -LiteralPath $candidate -Raw -Encoding UTF8 | ConvertFrom-Json } catch { continue }
        if ($receipt.SchemaVersion -ne 1 -or $receipt.Stage -cne $Name) { continue }
        if ($receipt.RomSHA256 -cne $identity.SHA256) { continue }
        if (!$receipt.PSObject.Properties['StageKey'] -or !$receipt.PSObject.Properties['Directory']) { continue }
        if ($receipt.Directory -cne $Directory -or $receipt.StageKey -cne $Key) { continue }
        if (@($receipt.Files).Count -eq 0) { continue }
        $directoryPath = Join-Path (Split-Path -Parent $candidate) $Directory
        if (!(Test-Path -LiteralPath $directoryPath -PathType Container)) { continue }
        return [pscustomobject]@{ Build = (Split-Path -Parent $candidate); Directory = $directoryPath; Receipt = $receipt }
    }
    return $null
}
function Test-StageReusePathLeak([string]$Target, [string]$DonorBuild, [string[]]$RelativePaths) {
    $needle = [IO.Path]::GetFullPath($DonorBuild).TrimEnd('\')
    foreach ($relative in $RelativePaths) {
        if ($relative -notmatch '\.(?:csv|json|txt|xml|html|htm|js|md|log)$') { continue }
        $file = [IO.Path]::GetFullPath((Join-Path $data $relative))
        if (!(Test-Path -LiteralPath $file -PathType Leaf)) { continue }
        if (Select-String -LiteralPath $file -SimpleMatch -Pattern $needle -Quiet) {
            throw "Reused stage output records its previous workspace location: $relative"
        }
    }
}
function Get-PreparationPlan([string]$BuildDirectory) {
    $entries = New-Object 'System.Collections.Generic.List[object]'
    foreach ($stage in @($script:DqixStageRegistry.Keys)) {
        $specification = $script:DqixStageRegistry[$stage]
        $state = 'run'
        $reason = 'no verified output for this build identity'
        $donorName = ''
        $receiptPath = Join-Path $BuildDirectory ('stage-' + $stage + '.json')
        if (Test-Path -LiteralPath $receiptPath -PathType Leaf) {
            $receipt = $null
            try { $receipt = Get-Content -LiteralPath $receiptPath -Raw -Encoding UTF8 | ConvertFrom-Json } catch { $receipt = $null }
            if ($null -ne $receipt -and $receipt.Stage -ceq $stage -and $receipt.RomSHA256 -ceq $identity.SHA256 -and
                $receipt.PSObject.Properties['StageKey'] -and $receipt.StageKey -ceq (Get-StageKey $stage)) {
                $state = 'hit'
                $reason = 'stage receipt matches this build identity'
            } elseif ($null -ne $receipt) {
                $state = 'stale'
                $reason = 'stage receipt identity differs from this build'
            }
        }
        if ($state -ne 'hit') {
            $donor = Find-StageDonor $stage $specification.Directory (Get-StageKey $stage)
            if ($null -ne $donor) {
                $state = 'reuse'
                $reason = 'verified output exists in another build with the same dependency key'
                $donorName = Split-Path -Leaf $donor.Build
            }
        }
        $entries.Add([pscustomobject]@{ Stage = $stage; Directory = $specification.Directory; State = $state; Reason = $reason; Donor = $donorName })
    }
    return $entries.ToArray()
}
if ($Plan) {
    # $plan would alias the [switch]$Plan parameter; keep the result separate.
    $stagePlan = Get-PreparationPlan -BuildDirectory $data
    Write-Host "ROM SHA256:            $($identity.SHA256)"
    Write-Host "Data fingerprint:      $fingerprint"
    Write-Host "Application fingerprint: $applicationFingerprint"
    Write-Host "Build directory:       $data$(if (!(Test-Path -LiteralPath $data -PathType Container)) { ' (absent)' })"
    Write-Host 'Structural plan only: stage outputs are verified when preparation runs; nothing was written.'
    foreach ($entry in $stagePlan) {
        $suffix = if ($entry.Donor) { ' from ' + $entry.Donor } else { '' }
        Write-Host ("  {0,-11} {1,-6} {2}{3}" -f $entry.Stage, $entry.State, $entry.Reason, $suffix)
    }
    return [pscustomobject]@{
        SchemaVersion = 1; Kind = 'dqix-preparation-plan'; PlanOnly = $true
        RomSHA256 = $identity.SHA256; DataFingerprint = $fingerprint
        ApplicationFingerprint = $applicationFingerprint; Build = $build
        DataWorkspace = $data; BuildExists = (Test-Path -LiteralPath $data -PathType Container)
        Stages = $stagePlan
    }
}
[void][IO.Directory]::CreateDirectory($scope)
$identityPath = Get-DqixLocalPath (Join-Path $scope 'rom-identity.json')
if (Test-Path -LiteralPath $identityPath) {
    $scopeIdentity = Get-Content -LiteralPath $identityPath -Raw | ConvertFrom-Json
    if ($scopeIdentity.SchemaVersion -ne 1 -or $scopeIdentity.Kind -cne 'dqix-rom-scope' -or $scopeIdentity.RomSHA256 -cne $identity.SHA256) { throw 'ROM scope identity collision or changed identity record; select a separate workspace.' }
} else {
    $null = Read-DqixPreparedWorkspace $scope $identity.SHA256
    $text = [ordered]@{SchemaVersion=1;Kind='dqix-rom-scope';RomSHA256=$identity.SHA256} | ConvertTo-Json
    $bytes = [Text.Encoding]::UTF8.GetBytes($text)
    $stream = [IO.File]::Open($identityPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
    try { $stream.Write($bytes,0,$bytes.Length) } finally { $stream.Dispose() }
}
[void][IO.Directory]::CreateDirectory($data)
$marker = Join-Path $data 'INCOMPLETE.txt'
Set-Content -LiteralPath $marker -Value 'Preparation is incomplete until all stages and launcher validation succeed.' -Encoding UTF8
# Auditable record of what this build was allowed to reuse, and why each stage
# key has the value it has. Wall-clock timings stay in the stage receipts.
$identityStages = New-Object 'System.Collections.Generic.List[object]'
foreach ($stage in @($preparation.Registry.Keys)) {
    $identityStages.Add([ordered]@{
        Stage = $stage; Directory = $preparation.Registry[$stage].Directory
        Upstream = @($preparation.Registry[$stage].Upstream)
        StageKey = $preparation.StageKeys[$stage]
        Dependencies = @($preparation.StageDependencies[$stage] | ForEach-Object { [ordered]@{ Path = $_.Path; SHA256 = $_.SHA256 } })
    })
}
[ordered]@{
    SchemaVersion = 1; Kind = 'dqix-preparation-identity'; RomSHA256 = $identity.SHA256
    DataFingerprint = $fingerprint; ApplicationFingerprint = $applicationFingerprint; Build = $build
    Stages = $identityStages.ToArray()
} | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $data 'preparation-identity.json') -Encoding UTF8
function Write-StageReceipt([string]$Name, [string]$Directory, [string]$Mode, [double]$ActionMilliseconds, [double]$TotalMilliseconds, [string]$ReusedFrom) {
    $files = @([DqixPreparationFiles]::Capture((Join-Path $data $Directory),$data,$CancellationToken))
    if ($files.Count -eq 0) { throw "Stage produced no files: $Name" }
    $upstreamKeys = [ordered]@{}
    foreach ($upstream in @(Get-StageUpstream $Name)) { $upstreamKeys[$upstream] = Get-StageKey $upstream }
    [ordered]@{
        SchemaVersion = 1; Stage = $Name; Directory = $Directory
        RomSHA256 = $identity.SHA256; Fingerprint = $fingerprint
        ApplicationFingerprint = $applicationFingerprint; CacheSchemaVersion = 1
        StageKey = (Get-StageKey $Name); UpstreamKeys = $upstreamKeys
        Dependencies = @(Get-StageDependencies $Name | ForEach-Object { [ordered]@{ Path = $_.Path; SHA256 = $_.SHA256 } })
        Mode = $Mode; ReusedFrom = $ReusedFrom
        ActionMilliseconds = $ActionMilliseconds; TotalMilliseconds = $TotalMilliseconds
        Files = $files
    } | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $data ('stage-' + $Name + '.json')) -Encoding UTF8
}
function Stage([string]$Name, [string]$Directory, [scriptblock]$Action) {
    $CancellationToken.ThrowIfCancellationRequested()
    $target = Get-DqixLocalPath (Join-Path $data $Directory)
    $receiptPath = Join-Path $data ('stage-' + $Name + '.json')
    $key = Get-StageKey $Name
    if (Test-Path -LiteralPath $receiptPath) {
        $null = Get-DqixLocalPath $receiptPath
        $receipt = Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json
        if ($receipt.SchemaVersion -ne 1 -or $receipt.RomSHA256 -cne $identity.SHA256 -or $receipt.Stage -cne $Name) { throw "Stale stage receipt: $Name" }
        if ($receipt.PSObject.Properties['StageKey'] -and $receipt.StageKey -cne $key) { throw "Stage dependency identity changed inside one build directory: $Name. Use -Force for a fresh build; existing data is retained." }
        if (@($receipt.Files).Count -eq 0) { throw "Empty stage receipt: $Name" }
        [DqixPreparationFiles]::Verify($target,$data,[string[]]@($receipt.Files | ForEach-Object {$_.Path}),[string[]]@($receipt.Files | ForEach-Object {$_.SHA256}),$CancellationToken)
        Progress "Verified completed stage: $Name"
        return
    }
    if (Test-Path -LiteralPath $target) { throw "Incomplete stage $Name retained at $target. Use -Force for a fresh build; no data is deleted." }
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $donor = Find-StageDonor $Name $Directory $key
    if ($null -ne $donor) {
        $donorLabel = Split-Path -Leaf $donor.Build
        Progress "Reusing verified stage: $Name from $donorLabel"
        try {
            Copy-Item -LiteralPath $donor.Directory -Destination $target -Recurse -ErrorAction Stop
            [DqixPreparationFiles]::Verify($target,$data,[string[]]@($donor.Receipt.Files | ForEach-Object {$_.Path}),[string[]]@($donor.Receipt.Files | ForEach-Object {$_.SHA256}),$CancellationToken)
            Test-StageReusePathLeak $target $donor.Build ([string[]]@($donor.Receipt.Files | ForEach-Object {$_.Path}))
            Write-StageReceipt $Name $Directory 'reused' 0 $clock.Elapsed.TotalMilliseconds $donorLabel
            Progress (("Reused verified stage: {0} from {1} ({2:N1}s)" -f $Name, $donorLabel, $clock.Elapsed.TotalSeconds))
            return
        } catch {
            if (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target -Recurse -Force -ErrorAction SilentlyContinue }
            Progress ("Stage reuse rejected: {0} ({1})" -f $Name, $_.Exception.Message)
        }
    }
    Progress "Preparing: $Name"
    $clock.Restart()
    & $Action | Out-Null
    $CancellationToken.ThrowIfCancellationRequested()
    $actionMs = $clock.Elapsed.TotalMilliseconds
    Progress "Hashing completed stage: $Name"
    Write-StageReceipt $Name $Directory 'executed' $actionMs $clock.Elapsed.TotalMilliseconds ''
    Progress (("Completed stage: {0} ({1:N1}s total; {2:N1}s action)" -f $Name,$clock.Elapsed.TotalSeconds,($actionMs/1000)))
}
function ResourceChild([string]$Name,[string]$Arguments){
    $start=[Diagnostics.ProcessStartInfo]::new();$start.FileName=Join-Path $PSHOME 'powershell.exe'
    $start.Arguments='-NoProfile -STA -ExecutionPolicy Bypass '+$Arguments
    $start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
    $child=[Diagnostics.Process]::new();$child.StartInfo=$start
    try{
        $CancellationToken.ThrowIfCancellationRequested()
        if(!$child.Start()){throw "Could not start resource stage: $Name"}
        $stdout=$child.StandardOutput.ReadToEndAsync();$stderr=$child.StandardError.ReadToEndAsync();$clock=[Diagnostics.Stopwatch]::StartNew()
        while(!$child.WaitForExit(100)){
            if($CancellationToken.IsCancellationRequested -or $clock.Elapsed.TotalMinutes-gt 10){
                $child.Kill();$child.WaitForExit();$CancellationToken.ThrowIfCancellationRequested();throw "Resource stage timed out: $Name"
            }
        }
        [IO.File]::WriteAllText((Join-Path $data ($Name+'-generation.log')),$stdout.Result+"`r`n"+$stderr.Result)
        if($child.ExitCode-ne 0){throw "Resource generation failed: $Name; see $data\$Name-generation.log"}
    }finally{$child.Dispose()}
}
# A build inherited from an earlier run must be accounted for before one stage of it is used. This is
# the refusal that keeps a folder nothing wrote from being read as this run's output.
$stageKeyMap = @{}
foreach ($name in @($script:DqixStageRegistry.Keys)) { $stageKeyMap[$name] = Get-StageKey $name }
Assert-DqixBuildStageFolders -Build $data -Registry $script:DqixStageRegistry -StageKeys $stageKeyMap
Stage 'extraction' 'UNPACKED' { & "$PSScriptRoot\Extract-DqixRom.ps1" -RomPath $RomPath -DataWorkspace $data -CancellationToken $CancellationToken }
Stage 'fonts' 'FONT_MASK_LIBRARY' { ResourceChild 'fonts' ('-File "'+$PSScriptRoot+'\Export-DqixFontMasks.ps1" -RomRoot "'+$data+'\UNPACKED" -OutputPath "'+$data+'\FONT_MASK_LIBRARY"') }
Stage 'symbols' 'SYMBOL_LIBRARY_ROM' { ResourceChild 'symbols' ('-File "'+$PSScriptRoot+'\Export-DqixRomSymbols.ps1" -Workspace "'+$data+'"') }
Stage 'textures' 'TEXTURE_EXPORT' { & "$PSScriptRoot\Export-DqixTextures.ps1" -InputPath (Join-Path $data 'UNPACKED\data') -OutputPath (Join-Path $data 'TEXTURE_EXPORT') -SkipConversions -CancellationToken $CancellationToken }
Stage '2d' 'TEXTURE_2D' { & "$PSScriptRoot\Export-Dqix2D.ps1" -ManifestPath (Join-Path $data 'TEXTURE_EXPORT\files.csv') -OutputDirectory (Join-Path $data 'TEXTURE_2D') -CancellationToken $CancellationToken }
Stage 'maps' 'TEXTURE_MAPS' { & "$PSScriptRoot\Export-DqixMapSources.ps1" -InventoryPath (Join-Path $data 'TEXTURE_2D\files.csv') -OutputPath (Join-Path $data 'TEXTURE_MAPS') -DataRoot $data }
Stage 'candidates' 'TEXTURE_CANDIDATES' { & "$PSScriptRoot\..\Get-DqixTextureCandidates.ps1" -Workspace $data -OutputDirectory (Join-Path $data 'TEXTURE_CANDIDATES') -CancellationToken $CancellationToken }
Stage 'context' 'TEXTURE_CONTEXT' { & "$PSScriptRoot\Set-DqixCandidateContext.ps1" -Workspace $data -CandidateDirectory (Join-Path $data 'TEXTURE_CANDIDATES') -OutputDirectory (Join-Path $data 'TEXTURE_CONTEXT') }
# Recovery writes the manifest the metadata stage consumes. It uses shipped helper types only: the
# discovery script that the library pipeline can call is not part of the release, so a prepared
# workspace could not depend on it.
Stage 'recovery' 'TEXTURE_WRAPPED' {
    # A resumed run verifies the earlier stages instead of executing them, so this stage cannot count on
    # another script having compiled these types first. The list is the one the texture export compiles.
    # One compile call: DqixGraphics needs NarcReader from DqixNarc.cs, and a type added in one call is not
    # visible to the next.
    if (!('DqixAssetContainers' -as [type]) -or !('DqixGraphics' -as [type])) {
        Add-Type -Path @('DqixAssetContainers.cs','DqixNarc.cs','DqixGpcVerifier.cs','DqixExportRules.cs','DqixGp2Extractor.cs','DqixLzDecompressor.cs','DqixGraphics.cs' | ForEach-Object { $(if (Test-Path -LiteralPath (Join-Path (Split-Path -Parent $PSScriptRoot) $_) -PathType Leaf) { Join-Path (Split-Path -Parent $PSScriptRoot) $_ } elseif (Test-Path -LiteralPath (Join-Path $PSScriptRoot $_) -PathType Leaf) { Join-Path $PSScriptRoot $_ } else { $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path (Split-Path -Parent $PSScriptRoot) 'src\DqixDesktop') -Recurse -File -Filter $_ -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path (Split-Path -Parent $PSScriptRoot) 'data') -File -Filter $_ -ErrorAction SilentlyContinue); if ($dqixHit.Count -gt 0) { $dqixHit[0].FullName } else { Join-Path $PSScriptRoot $_ } }) }) -ReferencedAssemblies System.Drawing, System.Core
    }
    $wrappedRoot = Join-Path $data 'TEXTURE_WRAPPED'
    [IO.Directory]::CreateDirectory((Join-Path $wrappedRoot 'decoded')) | Out-Null
    $records = [Collections.Generic.List[object]]::new()
    $reviews = [Collections.Generic.List[object]]::new()
    $script:recovered = 0
    $examined = 0
    function Find-WrappedNitro([byte[]]$Bytes, $Root, [string]$Source, [string]$Chain, [string]$Context, [int]$Depth) {
        if ($Depth -gt 8) { throw 'Wrapper nesting exceeds the configured limit.' }
        $magic = [DqixAssetContainers]::Signature($Bytes)
        if ($magic -in @('BMD0','BTX0','BTP0')) {
            $script:recovered++
            $extension = @{ BMD0 = '.nsbmd'; BTX0 = '.nsbtx'; BTP0 = '.nsbtp' }[$magic]
            $path = Join-Path $wrappedRoot ('decoded\r{0:D7}{1}' -f $script:recovered, $extension)
            [IO.File]::WriteAllBytes($path, $Bytes)
            $records.Add([pscustomobject]@{
                Key = 'WRAPPED:' + [DqixAssetContainers]::Hash([Text.Encoding]::UTF8.GetBytes($Source))
                Source = $Source; Path = (ConvertTo-DqixBuildRelativePath $data $Root.Path)
                Decoded = (ConvertTo-DqixBuildRelativePath $data $path); Parent = $Context
                Status = 'recovered-nitro'; Canonical = ''; Context = $Context; IsNitro = $true
                WrapperChain = $Chain; RootOriginalId = 'TEXTURE_EXPORT:' + $Root.Id
                DecodedSHA256 = [DqixAssetContainers]::Hash($Bytes)
            })
        }
        elseif ($magic -eq 'NARC') {
            $containerHash = [DqixAssetContainers]::Hash([Text.Encoding]::UTF8.GetBytes($Source))
            foreach ($member in [DqixAssetContainers]::ReadNarc($Bytes)) {
                $name = 'member[{0:D4}]' -f $member.Index
                $step = [ordered]@{ Type = 'NARC'; Index = $member.Index; Offset = $member.Offset; Length = $member.Length }
                Find-WrappedNitro $member.Data $Root ($Source + ' > ' + $name) ($Chain + '|' + ($step | ConvertTo-Json -Compress)) ('WRAPPED:container:' + $containerHash) ($Depth + 1)
            }
        }
        elseif ($Bytes.Length -ge 4 -and $Bytes[0] -eq 16) {
            $decoded = [DqixAssetContainers]::DecodeLz10($Bytes)
            Find-WrappedNitro $decoded $Root ($Source + ' > LZ10') ($Chain + '|{"Type":"LZ10"}') $Context ($Depth + 1)
        }
    }
    foreach ($row in @(Import-Csv -LiteralPath (Join-Path $data 'TEXTURE_EXPORT\files.csv'))) {
        $CancellationToken.ThrowIfCancellationRequested()
        if ($row.Status -ne 'unresolved') { continue }
        # Every unresolved row is examined, not one archive: the manifest must cover the whole ROM, and
        # the byte test below is what decides whether a row is a wrapper at all.
        $rowPath = Resolve-DqixBuildPath $data $row.Path
        $bytes = [IO.File]::ReadAllBytes($rowPath)
        # A sprite header can overlap the LZ10 header, so validate the whole SPR before ruling it out.
        $validSprite = $false
        if ($bytes.Length -ge 4 -and $bytes[0] -eq 16 -and $bytes[1] -eq 0 -and $bytes[2] -in @(3,4) -and $bytes[3] -eq 0) {
            try { $null = [DqixGraphics]::ReadSprite($bytes); $validSprite = $true } catch { $validSprite = $false }
        }
        if ($bytes.Length -ge 4 -and $bytes[0] -eq 16 -and !$validSprite) {
            # One wrapper that does not decode is a review item, not the end of the whole stage.
            $examined++
            try { Find-WrappedNitro $bytes ([pscustomobject]@{ Id = $row.Id; Path = $rowPath }) $row.Source '' ('TEXTURE_EXPORT:' + $row.Parent) 0 }
            catch {
                $reviews.Add([pscustomobject]@{ Source = $row.Source; SourcePath = (ConvertTo-DqixBuildRelativePath $data $rowPath)
                    OriginalId = 'TEXTURE_EXPORT:' + $row.Id; Reason = 'Wrapper recovery failed: ' + $_.Exception.Message })
            }
        }
    }
    # Zero recovered is a valid result on a ROM whose export already resolved every Nitro payload: the
    # manifest then carries no row. The counts are written down, so this is a recorded empty result,
    # never a silent pass. The library stage still has to find the model rows itself.
    $resourcesPath = Join-Path $wrappedRoot 'resources.csv'
    if ($records.Count -gt 0) { $records | Export-Csv -LiteralPath $resourcesPath -NoTypeInformation -Encoding UTF8 }
    else { '"Key","Source","Path","Decoded","Parent","Status","Canonical","Context","IsNitro","WrapperChain","RootOriginalId","DecodedSHA256"' | Set-Content -LiteralPath $resourcesPath -Encoding UTF8 }
    $reviewPath = Join-Path $wrappedRoot 'review.csv'
    if ($reviews.Count -gt 0) { $reviews | Export-Csv -LiteralPath $reviewPath -NoTypeInformation -Encoding UTF8 }
    else { '"Source","SourcePath","OriginalId","Reason"' | Set-Content -LiteralPath $reviewPath -Encoding UTF8 }
    [ordered]@{ WrapperSourcesExamined = $examined; NitroResources = $records.Count; ReviewItems = $reviews.Count
        FullGameCompletenessClaimed = $false } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $wrappedRoot 'summary.json') -Encoding UTF8
    Write-Host ('Wrapper recovery: examined ' + $examined + '; recovered ' + $records.Count + '; unresolved ' + $reviews.Count)
}
# The recovery manifest must reach this stage: this is the difference that made a workspace hold zero
# .nsbmd occurrences while Invoke-DqixLibraryPipeline.ps1 made one that holds them.
Stage 'metadata' 'TEXTURE_METADATA' { & "$PSScriptRoot\Add-DqixReplacementMetadata.ps1" -Workspace $data -CandidateDirectory (Join-Path $data 'TEXTURE_CONTEXT') -OutputDirectory (Join-Path $data 'TEXTURE_METADATA') -AdditionalResourcesPaths @((Join-Path $data 'TEXTURE_WRAPPED\resources.csv')) -CancellationToken $CancellationToken }
Stage 'library' 'TEXTURE_LIBRARY' {
    & "$PSScriptRoot\..\Build-DqixTextureLibrary.ps1" -CandidatePath (Join-Path $data 'TEXTURE_METADATA\candidates.csv') -ReviewPath (Join-Path $data 'TEXTURE_METADATA\review.csv') -OutputDirectory (Join-Path $data 'TEXTURE_LIBRARY') -CancellationToken $CancellationToken
    $summary = Get-Content -LiteralPath (Join-Path $data 'TEXTURE_LIBRARY\summary.json') -Raw | ConvertFrom-Json
    if ($summary.CopyFailures -gt 0 -or $summary.InvalidImages -gt 0) { throw 'Library image validation/copy failed; check the review report and use a shorter workspace path if needed.' }
    Copy-Item -LiteralPath (Join-Path $data 'TEXTURE_METADATA\candidates.csv') -Destination (Join-Path $data 'TEXTURE_LIBRARY\candidates.csv')
    Copy-Item -LiteralPath (Join-Path $data 'TEXTURE_MAPS\obg-sources.csv') -Destination (Join-Path $data 'TEXTURE_LIBRARY\obg-sources.csv')
    # A workspace with zero model rows cannot list a model, so it stops here instead of on the Models page.
    $modelRows = @(Get-Content -LiteralPath (Join-Path $data 'TEXTURE_LIBRARY\occurrences.csv') | Select-Object -Skip 1 | Where-Object { $_ -match '\.nsbmd' })
    if ($modelRows.Count -eq 0) { throw 'Prepared workspace has zero .nsbmd occurrence rows in TEXTURE_LIBRARY\occurrences.csv; the wrapper recovery manifest did not reach the metadata stage.' }
    Write-Host ('Model occurrence rows: ' + $modelRows.Count)
}
Stage 'checkpoint' 'checkpoint' { & "$PSScriptRoot\New-DqixRomCheckpoint.ps1" -ManifestDirectory (Join-Path $data 'TEXTURE_LIBRARY') -OutputDirectory (Join-Path $data 'checkpoint') -SourceRoot $data -RomSHA256 $identity.SHA256 -IncludeResourcePackages -CancellationToken $CancellationToken }
Stage 'inventory' 'UNIVERSAL_INVENTORY' { & "$PSScriptRoot\Export-DqixUniversalInventory.ps1" -RomPath $RomPath -Workspace $data -OutputDirectory (Join-Path $data 'UNIVERSAL_INVENTORY') -CancellationToken $CancellationToken }
Stage 'semantic-index' 'SEMANTIC_INDEX' { & "$PSScriptRoot\Build-DqixSemanticIndex.ps1" -Workspace $data -InventoryPath (Join-Path $data 'UNIVERSAL_INVENTORY\universal-inventory.json') -Force }
Stage 'equipment-index' 'evidence\index' { & "$PSScriptRoot\Build-DqixPlayerPreviewInventoryIndex.ps1" -Workspace $data -InventoryPath (Join-Path $data 'UNIVERSAL_INVENTORY\universal-inventory.json') -OutputPath (Join-Path $data 'evidence\index\equipment-inventory-index.json') }
Progress 'Validating the actual launcher in a fresh process'
$checkpoint = Join-Path $data 'checkpoint\viewer-checkpoint.json'
$start = [Diagnostics.ProcessStartInfo]::new()
$start.FileName = Join-Path $PSHOME 'powershell.exe'
$start.Arguments = '-NoProfile -STA -ExecutionPolicy Bypass -File "' + $PSScriptRoot + '\Start-DqixTextureViewer.ps1" -CheckpointPath "' + $checkpoint + '" -ValidateOnly'
$start.UseShellExecute = $false; $start.CreateNoWindow = $true
$start.RedirectStandardOutput = $true; $start.RedirectStandardError = $true
$process = [Diagnostics.Process]::new(); $process.StartInfo = $start
try {
    if (!$process.Start()) { throw 'Could not launch startup validator.' }
    $stdout = $process.StandardOutput.ReadToEndAsync(); $stderr = $process.StandardError.ReadToEndAsync()
    $clock = [Diagnostics.Stopwatch]::StartNew()
    while (!$process.WaitForExit(100)) {
        if ($CancellationToken.IsCancellationRequested -or $clock.Elapsed.TotalMinutes -gt 10) {
            $process.Kill(); $process.WaitForExit(); $CancellationToken.ThrowIfCancellationRequested(); throw 'Launcher validation timed out.'
        }
    }
    [IO.File]::WriteAllText((Join-Path $data 'startup-validation.log'), $stdout.Result + "`r`n" + $stderr.Result)
    if ($process.ExitCode -ne 0) { throw "Launcher validation failed; see $data\startup-validation.log" }
} finally { $process.Dispose() }
$CancellationToken.ThrowIfCancellationRequested()
# Recompute every hash from disk: a stage that reused a donor must never be
# activated if the sources moved underneath it during the run.
$finalPreparation = Get-DqixPreparationIdentity -Root (Split-Path -Parent $PSScriptRoot) -RomSHA256 $identity.SHA256 -Fresh
if ($finalPreparation.DataFingerprint -cne $fingerprint) { throw 'Preparation source files changed during preparation; no workspace was activated.' }
# The same check after the last stage: activation must not publish a build that holds a folder nothing
# accounts for, even if one appeared during the run.
Assert-DqixBuildStageFolders -Build $data -Registry $script:DqixStageRegistry -StageKeys $stageKeyMap
# Record the database schema separately from the application version. A new preparation writes
# schema 2 and a portable pointer; application-only updates do not change either.
$null = [DqixDatabaseSchema]::WriteManifest($data, $identity.SHA256, $fingerprint, $build, [DqixDatabaseSchema]::CurrentApplicationVersion(), 0)
$dataRelative = Get-DqixSafeRelativePath $data $scope 'DataWorkspaceRelative'
$checkpointRelative = Get-DqixSafeRelativePath $checkpoint $data 'CheckpointRelative'
$result = [ordered]@{SchemaVersion=2;Kind='dqix-prepared-workspace';RomSHA256=$identity.SHA256;Fingerprint=$fingerprint;
    ApplicationFingerprint=$applicationFingerprint;DataWorkspaceRelative=$dataRelative;
    CheckpointRelative=$checkpointRelative;CheckpointSHA256=(Get-FileHash -LiteralPath $checkpoint -Algorithm SHA256).Hash}
$pointer = Join-Path $scope 'prepared-workspace.json'
if (Test-Path -LiteralPath $pointer) { $null = Read-DqixPreparedWorkspace $scope $identity.SHA256 }
$temp = $pointer + '.' + [guid]::NewGuid().ToString('N') + '.tmp'
$result | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $temp -Encoding UTF8
if (Test-Path -LiteralPath $pointer) { [IO.File]::Replace($temp, $pointer, [NullString]::Value) } else { [IO.File]::Move($temp, $pointer) }
Remove-Item -LiteralPath $marker
Progress 'Preparation complete: launcher validated textures, fonts and candidate-only symbols generated from this ROM.'
[pscustomobject]$result
