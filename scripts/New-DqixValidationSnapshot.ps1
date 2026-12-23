[CmdletBinding()]
param([string]$Workspace,[string]$CheckpointPath,[string]$SnapshotDirectory)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if(!$Workspace){$Workspace = (Split-Path -Parent $PSScriptRoot)}
$Workspace=[IO.Path]::GetFullPath($Workspace).TrimEnd('\')
function SnapshotPath([string]$path){
    if(!$path -or $path.StartsWith('\\') -or $path.Contains([string][char]0)){throw 'Explicit local snapshot paths are required.'}
    if(![IO.Path]::IsPathRooted($path)){$path=Join-Path $Workspace $path}
    $full=[IO.Path]::GetFullPath($path)
    if(!$full.StartsWith($Workspace+'\',[StringComparison]::OrdinalIgnoreCase) -or $full.IndexOf(':',2) -ge 0){throw "Snapshot path escapes workspace: $path"}
    for($walk=$full;$walk -and $walk -ine $Workspace;$walk=[IO.Path]::GetDirectoryName($walk)){
        if((Test-Path -LiteralPath $walk) -and ((Get-Item -LiteralPath $walk -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "Snapshot reparse point prohibited: $walk"}
    }
    return $full
}
function Hash([string]$path){return (Get-FileHash -LiteralPath (SnapshotPath $path) -Algorithm SHA256).Hash.ToLowerInvariant()}
function HelperNames([string]$initializer){
    $tokens=$null;$errors=$null
    $ast=[Management.Automation.Language.Parser]::ParseFile($initializer,[ref]$tokens,[ref]$errors)
    if($errors.Count){throw 'Startup script cannot be parsed for snapshot capture.'}
    $assignments=@($ast.FindAll({param($n) $n -is [Management.Automation.Language.AssignmentStatementAst] -and $n.Left -is [Management.Automation.Language.VariableExpressionAst] -and $n.Left.VariablePath.UserPath -ceq 'helpers'},$true))
    $names=[Collections.Generic.List[string]]::new()
    foreach($assignment in $assignments){
        # Inspect literal AST nodes only; never evaluate or execute the working startup script.
        $nodes=@($assignment.Right.FindAll({param($node) $true},$true))
        $allowed=@('StatementBlockAst','PipelineAst','CommandExpressionAst','ArrayExpressionAst','ArrayLiteralAst','StringConstantExpressionAst')
        if(@($nodes|Where-Object {$_.GetType().Name -notin $allowed}).Count){throw 'Snapshot capture requires a literal helper list, not dynamic startup expressions.'}
        foreach($literal in @($nodes|Where-Object {$_ -is [Management.Automation.Language.StringConstantExpressionAst]})){
            $value=$literal.Value
            if($value -isnot [string] -or $value -notmatch '^Dqix[A-Za-z0-9]+\.cs$'){throw 'Snapshot capture requires a literal local C# helper list.'}
            if(!$names.Contains($value)){$names.Add($value)}
        }
    }
    if($names.Count -lt 4 -or $names.Count -gt 64){throw 'Snapshot helper count limit.'}
    return $names.ToArray()
}
if(!$CheckpointPath){$CheckpointPath='TEXTURE_LIBRARY_V2.work\obg-recovery-20261013\integration-v3\checkpoint\viewer-checkpoint.json'}
$CheckpointPath=SnapshotPath $CheckpointPath
if(!$SnapshotDirectory){$SnapshotDirectory=Join-Path $Workspace ('TEXTURE_LIBRARY_V2.work\validation-snapshots\snapshot_'+[guid]::NewGuid().ToString('N'))}
$SnapshotDirectory=(SnapshotPath $SnapshotDirectory).TrimEnd('\')
foreach($name in @('UNPACKED','TEXTURE_EXPORT','TEXTURE_WRAPPED_ALL','TEXTURE_LIBRARY_V2','VIEWER_USER_DATA','FONT_MASK_LIBRARY')){
    $root=Join-Path $Workspace $name
    if($SnapshotDirectory -ieq $root -or $SnapshotDirectory.StartsWith($root+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Snapshot output cannot be inside protected inputs.'}
}
if(Test-Path -LiteralPath $SnapshotDirectory){throw 'Validation snapshot output must be fresh; existing snapshots are never overwritten.'}
[void][IO.Directory]::CreateDirectory($SnapshotDirectory)
$user=[Security.Principal.WindowsIdentity]::GetCurrent().User
$security=[Security.AccessControl.DirectorySecurity]::new();$security.SetOwner($user);$security.SetAccessRuleProtection($true,$false)
$security.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new($user,[Security.AccessControl.FileSystemRights]::FullControl,
    [Security.AccessControl.InheritanceFlags]'ContainerInherit,ObjectInherit',[Security.AccessControl.PropagationFlags]::None,[Security.AccessControl.AccessControlType]::Allow))
[IO.Directory]::SetAccessControl($SnapshotDirectory,$security)
[IO.File]::WriteAllText((Join-Path $SnapshotDirectory 'INCOMPLETE.txt'),'Capture has not been sealed. Do not use this directory for validation.')
$sourceCheckpointHash=Hash $CheckpointPath
$checkpoint=Get-Content -LiteralPath $CheckpointPath -Raw|ConvertFrom-Json
if($checkpoint.SchemaVersion -ne 1 -or $checkpoint.Status -cne 'validated' -or !$checkpoint.ArtifactValidated -or $checkpoint.PublicationPerformed){throw 'A validated private checkpoint is required.'}
$dataInputs=[Collections.Generic.List[object]]::new()
foreach($entry in $checkpoint.Manifests){
    if([IO.Path]::GetFileName($entry.Name) -cne $entry.Name){throw 'Invalid checkpoint manifest filename.'}
    $file=SnapshotPath (Join-Path $checkpoint.ManifestDirectory $entry.Name)
    $hash=Hash $file
    if($hash -ine $entry.SHA256){throw "Checkpoint manifest changed: $($entry.Name)"}
    $dataInputs.Add([pscustomobject]@{Path=$file;SHA256=$hash;Bytes=(Get-Item -LiteralPath $file).Length;Kind='catalog-manifest'})
}
foreach($spec in @(@{Path=$CheckpointPath;Kind='original-checkpoint'},@{Path=(Join-Path $Workspace 'TEXTURE_EXPORT\files.csv');Kind='native-inventory'})){
    $file=SnapshotPath $spec.Path
    $dataInputs.Add([pscustomobject]@{Path=$file;SHA256=(Hash $file);Bytes=(Get-Item -LiteralPath $file).Length;Kind=$spec.Kind})
}
$captured=$false;$captureLog=[Collections.Generic.List[object]]::new()
for($attempt=1;$attempt -le 3;$attempt++){
    $initializer=SnapshotPath 'Initialize-DqixViewerStartup.ps1'
    $initializerHash=Hash $initializer
    $helpers=@(HelperNames $initializer)
    $names=@($helpers)+@('Initialize-DqixViewerStartup.ps1','Start-DqixTextureViewer.ps1','DqixFileSafety.ps1','DqixWorkspace.ps1','DqixPreparationFiles.cs','DqixGraphicsAdmission.ps1','dqix-language-evidence.json','dqix-sprite-layout-evidence.json',
        'Initialize-DqixValidationSnapshot.ps1','New-DqixValidationSnapshot.ps1','Invoke-DqixMonsterAnimationSweep.ps1','Test-DqixMonsterSweepChecks.cs','Test-DqixMonsterAnimationSweep.ps1','Test-DqixValidationSnapshot.ps1',
        'apicula-latest-windows\apicula.exe')
    if(Test-Path -LiteralPath (Join-Path $Workspace 'data\dqix-asset-links.json')){$names+='dqix-asset-links.json'}
    $names=@($names|Sort-Object -Unique)
    $before=@{};foreach($name in $names){$before[$name]=Hash (Join-Path $Workspace $name)}
    if($before['Initialize-DqixViewerStartup.ps1'] -cne $initializerHash){$captureLog.Add([pscustomobject]@{Attempt=$attempt;Changed=@('helper-list')});continue}
    $candidate=Join-Path $SnapshotDirectory ('capture-'+$attempt);[void][IO.Directory]::CreateDirectory($candidate)
    foreach($name in $names){
        $destination=Join-Path $candidate $name
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination))
        [IO.File]::Copy((SnapshotPath (Join-Path $Workspace $name)),$destination,$false)
    }
    $changed=@(foreach($name in $names){
        if((Hash (Join-Path $Workspace $name)) -cne $before[$name] -or (Hash (Join-Path $candidate $name)) -cne $before[$name]){$name}
    })
    $captureLog.Add([pscustomobject]@{Attempt=$attempt;Changed=$changed})
    if($changed.Count){continue}
    if($before['apicula-latest-windows\apicula.exe'] -cne 'b546d35960a9b48514457d9998a1ae8b214019fcbd2406c782cb7a15d98597d8'){throw 'Snapshot converter is not the pinned supported executable.'}
    $code=Join-Path $SnapshotDirectory 'code';[IO.Directory]::Move($candidate,$code)
    $captured=$true;break
}
if(!$captured){throw 'Working source files changed during all three capture attempts. The unsealed capture has been retained.'}
$inputDirectory=Join-Path $SnapshotDirectory 'inputs';[void][IO.Directory]::CreateDirectory($inputDirectory)
$checkpointCopy=Join-Path $inputDirectory 'viewer-checkpoint.json';[IO.File]::Copy($CheckpointPath,$checkpointCopy,$false)
if((Hash $checkpointCopy) -cne $sourceCheckpointHash -or (Hash $CheckpointPath) -cne $sourceCheckpointHash){throw 'Checkpoint changed during snapshot capture.'}
foreach($entry in $dataInputs){if((Hash $entry.Path) -cne $entry.SHA256){throw "Snapshot data input changed during capture: $($entry.Path)"}}
$files=[Collections.Generic.List[object]]::new()
foreach($name in $names){$file=Join-Path $code $name;$files.Add([pscustomobject]@{Path=('code\'+$name);SHA256=(Hash $file);Bytes=(Get-Item -LiteralPath $file).Length})}
$files.Add([pscustomobject]@{Path='inputs\viewer-checkpoint.json';SHA256=$sourceCheckpointHash;Bytes=(Get-Item -LiteralPath $checkpointCopy).Length})
$manifest=[pscustomobject]@{Kind='dqix-validation-code-snapshot';SchemaVersion=1;CreatedUtc=[DateTime]::UtcNow.ToString('o');DataWorkspace=$Workspace;CodeRelative='code';
    CheckpointRelative='inputs\viewer-checkpoint.json';CheckpointSHA256=$sourceCheckpointHash;OriginalCheckpoint=$CheckpointPath;
    Helpers=$helpers;Files=$files.ToArray();Inputs=$dataInputs.ToArray();CaptureAttempts=$captureLog.ToArray();NativeWriteback=$false;
    Qualification='Independent read-only code/converter copies. Original dataset remains in place and hash-verified. No results from earlier code profiles are relabelled.'}
$manifestPath=Join-Path $SnapshotDirectory 'snapshot.json'
[IO.File]::WriteAllText($manifestPath,($manifest|ConvertTo-Json -Depth 9),[Text.UTF8Encoding]::new($false))
$manifestHash=Hash $manifestPath
[IO.File]::WriteAllText($manifestPath+'.sha256',$manifestHash)
foreach($entry in $files){$file=SnapshotPath (Join-Path $SnapshotDirectory $entry.Path);[IO.File]::SetAttributes($file,([IO.File]::GetAttributes($file) -bor [IO.FileAttributes]::ReadOnly))}
foreach($file in @($manifestPath,($manifestPath+'.sha256'))){[IO.File]::SetAttributes($file,([IO.File]::GetAttributes($file) -bor [IO.FileAttributes]::ReadOnly))}
Remove-Item -LiteralPath (Join-Path $SnapshotDirectory 'INCOMPLETE.txt') -Force
[pscustomobject]@{SnapshotManifest=$manifestPath;SnapshotSHA256=$manifestHash;CodeDirectory=$code;DataWorkspace=$Workspace;Files=$files.Count;Helpers=$helpers.Count}
