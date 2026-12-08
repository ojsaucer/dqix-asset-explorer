[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$RomPath,
    [string]$Workspace,
    [switch]$Force,
    [hashtable]$ProgressState,
    [Threading.CancellationToken]$CancellationToken = [Threading.CancellationToken]::None
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\DqixWorkspace.ps1"
$Workspace = (Resolve-DqixWorkspace $Workspace).Workspace
$RomPath = Get-DqixLocalPath $RomPath
$Workspace = Assert-DqixPreparationWorkspace $Workspace $RomPath
& "$PSScriptRoot\Verify-DqixDependencies.ps1" -Workspace $PSScriptRoot
$CancellationToken.ThrowIfCancellationRequested()
if (!('DqixRomImport' -as [type])) { Add-Type -Path "$PSScriptRoot\DqixRomImport.cs" }
$identity = [DqixRomImport]::Read($RomPath)
if (!$identity.Supported) { throw $identity.Reason }
$scope = [DqixRomImport]::ResolveWorkspace($identity, $Workspace)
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
function Fingerprint {
    $spec = Get-Content -LiteralPath "$PSScriptRoot\dqix-release-files.json" -Raw | ConvertFrom-Json
    $lines = @($spec.Files | Sort-Object | ForEach-Object { $_ + ':' + (Get-FileHash -LiteralPath (Join-Path $PSScriptRoot $_) -Algorithm SHA256).Hash })
    $lines += 'tool:' + (Get-FileHash -LiteralPath (Join-Path $PSScriptRoot $spec.Tool.Path) -Algorithm SHA256).Hash
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes(($lines -join "`n")))).Replace('-','').ToLowerInvariant() }
    finally { $sha.Dispose() }
}
$fingerprint = Fingerprint
$build = 'b-' + $fingerprint.Substring(0,12)
if ($Force) { $build += '-' + [guid]::NewGuid().ToString('N').Substring(0,8) }
$data = Get-DqixLocalPath (Join-Path $scope $build)
[void][IO.Directory]::CreateDirectory($data)
$marker = Join-Path $data 'INCOMPLETE.txt'
Set-Content -LiteralPath $marker -Value 'Preparation is incomplete until all stages and launcher validation succeed.' -Encoding UTF8
function Progress([string]$Text) {
    if ($ProgressState) { $ProgressState.Phase = $Text }
    Write-Host $Text
}
function Stage([string]$Name, [string]$Directory, [scriptblock]$Action) {
    $CancellationToken.ThrowIfCancellationRequested()
    $target = Get-DqixLocalPath (Join-Path $data $Directory)
    $receiptPath = Join-Path $data ('stage-' + $Name + '.json')
    if (Test-Path -LiteralPath $receiptPath) {
        $null = Get-DqixLocalPath $receiptPath
        $receipt = Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json
        if ($receipt.SchemaVersion -ne 1 -or $receipt.RomSHA256 -cne $identity.SHA256 -or $receipt.Fingerprint -cne $fingerprint -or $receipt.Stage -cne $Name) { throw "Stale stage receipt: $Name" }
        if (@($receipt.Files).Count -eq 0) { throw "Empty stage receipt: $Name" }
        [DqixPreparationFiles]::Verify($target,$data,[string[]]@($receipt.Files | ForEach-Object {$_.Path}),[string[]]@($receipt.Files | ForEach-Object {$_.SHA256}),$CancellationToken)
        Progress "Verified completed stage: $Name"
        return
    }
    if (Test-Path -LiteralPath $target) { throw "Incomplete stage $Name retained at $target. Use -Force for a fresh build; no data is deleted." }
    Progress "Preparing: $Name"
    $clock = [Diagnostics.Stopwatch]::StartNew()
    & $Action | Out-Null
    $CancellationToken.ThrowIfCancellationRequested()
    $actionMs = $clock.Elapsed.TotalMilliseconds
    Progress "Hashing completed stage: $Name"
    $files = @([DqixPreparationFiles]::Capture($target,$data,$CancellationToken))
    if ($files.Count -eq 0) { throw "Stage produced no files: $Name" }
    [ordered]@{SchemaVersion=1;Stage=$Name;RomSHA256=$identity.SHA256;Fingerprint=$fingerprint;ActionMilliseconds=$actionMs;TotalMilliseconds=$clock.Elapsed.TotalMilliseconds;Files=$files} |
        ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $receiptPath -Encoding UTF8
    Progress ("Completed stage: {0} ({1:N1}s total; {2:N1}s action)" -f $Name,$clock.Elapsed.TotalSeconds,($actionMs/1000))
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
Stage 'extraction' 'UNPACKED' { & "$PSScriptRoot\Extract-DqixRom.ps1" -RomPath $RomPath -DataWorkspace $data -CancellationToken $CancellationToken }
Stage 'fonts' 'FONT_MASK_LIBRARY' { ResourceChild 'fonts' ('-File "'+$PSScriptRoot+'\Export-DqixFontMasks.ps1" -RomRoot "'+$data+'\UNPACKED" -OutputPath "'+$data+'\FONT_MASK_LIBRARY"') }
Stage 'symbols' 'SYMBOL_LIBRARY_ROM' { ResourceChild 'symbols' ('-File "'+$PSScriptRoot+'\Export-DqixRomSymbols.ps1" -Workspace "'+$data+'"') }
Stage 'textures' 'TEXTURE_EXPORT' { & "$PSScriptRoot\Export-DqixTextures.ps1" -InputPath (Join-Path $data 'UNPACKED\data') -OutputPath (Join-Path $data 'TEXTURE_EXPORT') -SkipConversions -CancellationToken $CancellationToken }
Stage '2d' 'TEXTURE_2D' { & "$PSScriptRoot\Export-Dqix2D.ps1" -ManifestPath (Join-Path $data 'TEXTURE_EXPORT\files.csv') -OutputDirectory (Join-Path $data 'TEXTURE_2D') -CancellationToken $CancellationToken }
Stage 'maps' 'TEXTURE_MAPS' { & "$PSScriptRoot\Export-DqixMapSources.ps1" -InventoryPath (Join-Path $data 'TEXTURE_2D\files.csv') -OutputPath (Join-Path $data 'TEXTURE_MAPS') -DataRoot $data }
Stage 'candidates' 'TEXTURE_CANDIDATES' { & "$PSScriptRoot\Get-DqixTextureCandidates.ps1" -Workspace $data -OutputDirectory (Join-Path $data 'TEXTURE_CANDIDATES') -CancellationToken $CancellationToken }
Stage 'context' 'TEXTURE_CONTEXT' { & "$PSScriptRoot\Set-DqixCandidateContext.ps1" -Workspace $data -CandidateDirectory (Join-Path $data 'TEXTURE_CANDIDATES') -OutputDirectory (Join-Path $data 'TEXTURE_CONTEXT') }
Stage 'metadata' 'TEXTURE_METADATA' { & "$PSScriptRoot\Add-DqixReplacementMetadata.ps1" -Workspace $data -CandidateDirectory (Join-Path $data 'TEXTURE_CONTEXT') -OutputDirectory (Join-Path $data 'TEXTURE_METADATA') -CancellationToken $CancellationToken }
Stage 'library' 'TEXTURE_LIBRARY' {
    & "$PSScriptRoot\Build-DqixTextureLibrary.ps1" -CandidatePath (Join-Path $data 'TEXTURE_METADATA\candidates.csv') -ReviewPath (Join-Path $data 'TEXTURE_METADATA\review.csv') -OutputDirectory (Join-Path $data 'TEXTURE_LIBRARY') -CancellationToken $CancellationToken
    $summary = Get-Content -LiteralPath (Join-Path $data 'TEXTURE_LIBRARY\summary.json') -Raw | ConvertFrom-Json
    if ($summary.CopyFailures -gt 0 -or $summary.InvalidImages -gt 0) { throw 'Library image validation/copy failed; check the review report and use a shorter workspace path if needed.' }
    Copy-Item -LiteralPath (Join-Path $data 'TEXTURE_METADATA\candidates.csv') -Destination (Join-Path $data 'TEXTURE_LIBRARY\candidates.csv')
    Copy-Item -LiteralPath (Join-Path $data 'TEXTURE_MAPS\obg-sources.csv') -Destination (Join-Path $data 'TEXTURE_LIBRARY\obg-sources.csv')
}
Stage 'checkpoint' 'checkpoint' { & "$PSScriptRoot\New-DqixRomCheckpoint.ps1" -ManifestDirectory (Join-Path $data 'TEXTURE_LIBRARY') -OutputDirectory (Join-Path $data 'checkpoint') -SourceRoot $data -RomSHA256 $identity.SHA256 -IncludeResourcePackages -CancellationToken $CancellationToken }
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
if ((Fingerprint) -cne $fingerprint) { throw 'Application files changed during preparation; no workspace was activated.' }
$result = [ordered]@{SchemaVersion=1;Kind='dqix-prepared-workspace';RomSHA256=$identity.SHA256;Fingerprint=$fingerprint;DataWorkspace=$data;
    Checkpoint=$checkpoint;CheckpointSHA256=(Get-FileHash -LiteralPath $checkpoint -Algorithm SHA256).Hash}
$pointer = Join-Path $scope 'prepared-workspace.json'
if (Test-Path -LiteralPath $pointer) { $null = Read-DqixPreparedWorkspace $scope $identity.SHA256 }
$temp = $pointer + '.' + [guid]::NewGuid().ToString('N') + '.tmp'
$result | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $temp -Encoding UTF8
if (Test-Path -LiteralPath $pointer) { [IO.File]::Replace($temp, $pointer, [NullString]::Value) } else { [IO.File]::Move($temp, $pointer) }
Remove-Item -LiteralPath $marker
Progress 'Preparation complete: launcher validated textures, fonts and candidate-only symbols generated from this ROM.'
[pscustomobject]$result
