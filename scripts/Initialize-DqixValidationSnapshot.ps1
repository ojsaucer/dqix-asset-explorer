[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$SnapshotManifest,
    [Parameter(Mandatory=$true)][string]$SnapshotSHA256,
    [Parameter(Mandatory=$true)][string]$Workspace,
    [Parameter(Mandatory=$true)][string]$CacheDirectory,
    [Threading.CancellationToken]$CancellationToken=[Threading.CancellationToken]::None
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
function SnapshotLocal([string]$root,[string]$path){
    if(!$path -or $path.StartsWith('\\') -or $path.Contains([string][char]0)){throw 'Explicit local snapshot paths are required.'}
    $root=[IO.Path]::GetFullPath($root).TrimEnd('\')
    $full=[IO.Path]::GetFullPath($(if([IO.Path]::IsPathRooted($path)){$path}else{Join-Path $root $path}))
    if(!$full.StartsWith($root+'\',[StringComparison]::OrdinalIgnoreCase) -or $full.IndexOf(':',2) -ge 0){throw "Snapshot path escapes its root: $path"}
    for($walk=$full;$walk -and $walk -ine $root;$walk=[IO.Path]::GetDirectoryName($walk)){
        if((Test-Path -LiteralPath $walk) -and ((Get-Item -LiteralPath $walk -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "Snapshot reparse point prohibited: $walk"}
    }
    return $full
}
function Read-DqixValidationSnapshot([string]$path,[string]$expected,[string]$dataRoot,[Threading.CancellationToken]$token){
    if($expected -notmatch '^[0-9a-fA-F]{64}$'){throw 'An explicit snapshot manifest SHA256 is required.'}
    $path=SnapshotLocal $dataRoot $path
    if((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ine $expected){throw 'Snapshot manifest hash changed.'}
    $manifest=Get-Content -LiteralPath $path -Raw|ConvertFrom-Json
    if((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ine $expected){throw 'Snapshot manifest changed while reading.'}
    if($manifest.Kind -cne 'dqix-validation-code-snapshot' -or $manifest.SchemaVersion -ne 1 -or $manifest.NativeWriteback){throw 'Unsupported validation snapshot manifest.'}
    $dataRoot=[IO.Path]::GetFullPath($dataRoot).TrimEnd('\')
    if($manifest.DataWorkspace -ine $dataRoot){throw 'Snapshot data workspace mismatch.'}
    $root=[IO.Path]::GetDirectoryName($path)
    $code=SnapshotLocal $root $manifest.CodeRelative
    $checkpoint=SnapshotLocal $root $manifest.CheckpointRelative
    $names=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $files=@($manifest.Files);$total=0L
    if($files.Count -lt 5 -or $files.Count -gt 128){throw 'Snapshot file count limit.'}
    foreach($entry in $files){
        $token.ThrowIfCancellationRequested()
        $file=SnapshotLocal $root $entry.Path
        if(!$names.Add($file)){throw 'Duplicate snapshot file.'}
        $size=(Get-Item -LiteralPath $file -Force).Length;$total+=$size
        if($size -ne $entry.Bytes -or $size -gt 16777216 -or $total -gt 67108864 -or (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ine $entry.SHA256){throw "Snapshot file changed: $($entry.Path)"}
    }
    $helpers=@($manifest.Helpers)
    if($helpers.Count -lt 4 -or $helpers.Count -gt 64 -or @($helpers|Select-Object -Unique).Count -ne $helpers.Count){throw 'Snapshot helper list bounds/duplicates.'}
    foreach($helper in $helpers){
        if($helper -notmatch '^Dqix[A-Za-z0-9]+\.cs$' -or !$names.Contains((SnapshotLocal $code $helper))){throw "Unpinned snapshot helper: $helper"}
    }
    foreach($input in $manifest.Inputs){
        $token.ThrowIfCancellationRequested()
        $file=SnapshotLocal $dataRoot $input.Path
        if((Get-Item -LiteralPath $file -Force).Length -ne $input.Bytes -or (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ine $input.SHA256){throw "Snapshot data input changed: $($input.Path)"}
    }
    if(!$names.Contains($checkpoint) -or (Get-FileHash -LiteralPath $checkpoint -Algorithm SHA256).Hash -ine $manifest.CheckpointSHA256){throw 'Snapshot checkpoint is not pinned.'}
    return [pscustomobject]@{Manifest=$manifest;Path=$path;Root=$root;CodeDirectory=$code;Checkpoint=$checkpoint;Files=$files}
}
$state=Read-DqixValidationSnapshot $SnapshotManifest $SnapshotSHA256 $Workspace $CancellationToken
if([IO.Path]::GetFullPath($PSScriptRoot).TrimEnd('\') -ine $state.CodeDirectory){throw 'Run the copied snapshot initializer, not the working-tree initializer.'}
$cache=SnapshotLocal $Workspace $CacheDirectory
if($cache.StartsWith($state.Root+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Validation caches must be outside the sealed snapshot.'}
$checkpoint=Get-Content -LiteralPath $state.Checkpoint -Raw|ConvertFrom-Json
if($checkpoint.SchemaVersion -ne 1 -or $checkpoint.Status -cne 'validated' -or !$checkpoint.ArtifactValidated -or $checkpoint.PublicationPerformed){throw 'Snapshot checkpoint is not a validated private cohort.'}
$manifests=SnapshotLocal $Workspace $checkpoint.ManifestDirectory
$framework=[Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()
$wpf=Join-Path $framework 'WPF'
Add-Type -Path @($state.Manifest.Helpers|ForEach-Object {Join-Path $state.CodeDirectory $_}) -ReferencedAssemblies @('System.Drawing','System.Windows.Forms','System.Core','System.Web.Extensions','System.Xml','System.Xml.Linq','System.Xaml',
    (Join-Path $wpf 'WindowsBase.dll'),(Join-Path $wpf 'PresentationCore.dll'),(Join-Path $wpf 'PresentationFramework.dll'),(Join-Path $wpf 'WindowsFormsIntegration.dll'),[Management.Automation.PSObject].Assembly.Location)
if(![DqixModelOptions].GetField('CodeDirectory')){throw 'Snapshot loader does not support isolated code verification.'}
. (Join-Path $state.CodeDirectory 'DqixGraphicsAdmission.ps1')
$approvals=Read-DqixSpriteLayoutEvidence (Join-Path $state.CodeDirectory 'data\dqix-sprite-layout-evidence.json') $Workspace $true
$keys=[string[]]@($approvals.Values|ForEach-Object {$_.Source+[char]0+$_.SourceSHA256.ToLowerInvariant()})
$inputs=[Collections.Generic.List[DqixStartupInput]]::new()
foreach($entry in $state.Manifest.Files){
    $input=[DqixStartupInput]::new();$input.Path=SnapshotLocal $state.Root $entry.Path;$input.SHA256=$entry.SHA256;$inputs.Add($input)
}
foreach($entry in $state.Manifest.Inputs){
    $input=[DqixStartupInput]::new();$input.Path=SnapshotLocal $Workspace $entry.Path;$input.SHA256=$entry.SHA256
    $input.Csv=$entry.Kind -eq 'catalog-manifest' -and [IO.Path]::GetFileName($entry.Path) -cin @('assets.csv','occurrences.csv','obg-sources.csv')
    $inputs.Add($input)
}
$input=[DqixStartupInput]::new();$input.Path=$state.Path;$input.SHA256=$SnapshotSHA256;$inputs.Add($input)
$catalog=$null
try{
    $catalog=[DqixViewerStartup]::Load($manifests,$cache,'dqix-validation-snapshot-startup-v1',$inputs.ToArray(),$CancellationToken,[Action[string]]{param($message) Write-Host $message})
    $library=[DqixViewerLibrary]::new($catalog,$manifests,$keys)
    if($library.Items.Count -ne $checkpoint.CanonicalAssets -or $library.OccurrenceCount -ne $checkpoint.Occurrences){throw 'Snapshot catalog counts differ from its checkpoint.'}
    $options=[DqixModelOptions]::new();$options.Workspace=$Workspace;$options.CodeDirectory=$state.CodeDirectory
    foreach($helper in $state.Manifest.Helpers){
        $entry=@($state.Files|Where-Object Path -IEQ ('code\'+$helper))
        if($entry.Count -ne 1){throw "Missing snapshot helper binding: $helper"}
        $options.HelperHashes.Add($helper,$entry[0].SHA256)
    }
    $library.ModelOptions=$options
    $null=Read-DqixValidationSnapshot $SnapshotManifest $SnapshotSHA256 $Workspace $CancellationToken
    [pscustomobject]@{Library=$library;Checkpoint=$state.Checkpoint;CodeDirectory=$state.CodeDirectory;Snapshot=$state;CacheState=$catalog.CacheState;Fingerprint=$catalog.Fingerprint}
    $catalog=$null
}finally{if($catalog){$catalog.Dispose()}}
