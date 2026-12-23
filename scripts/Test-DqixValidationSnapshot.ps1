[CmdletBinding()]
param([string]$SnapshotManifest)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
. "$PSScriptRoot\DqixTestOutput.ps1"
$run=New-DqixTestRun 'vsnap'
trap { $failure=$_; Clear-DqixTestRun -Path $run -Quiet; throw $failure }
$root=Join-Path $run 'snapshot';$code=Join-Path $root 'code';$inputs=Join-Path $root 'inputs'
foreach($path in @($run,$root,$code,$inputs)){[void][IO.Directory]::CreateDirectory($path)}
$checks=[Collections.Generic.List[object]]::new()
function Assert($name,[bool]$ok){$checks.Add([pscustomobject]@{Name=$name;Passed=$ok});if(!$ok){throw "FAIL: $name"}}
function Text([string]$path,[string]$value){[IO.File]::WriteAllText($path,$value)}
function Hash([string]$path){return (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()}
function Reject($name,[scriptblock]$action,$pattern){
    $message='';try{& $action|Out-Null}catch{$exception=$_.Exception;while($exception.InnerException){$exception=$exception.InnerException};$message=$exception.Message}
    Assert ($name+' ['+$message+']') ($message -match $pattern)
}
foreach($spec in @(@{File='Initialize-DqixValidationSnapshot.ps1';Functions=@('SnapshotLocal','Read-DqixValidationSnapshot')},@{File='New-DqixValidationSnapshot.ps1';Functions=@('HelperNames')})){
    $tokens=$null;$errors=$null;$ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot $spec.File),[ref]$tokens,[ref]$errors)
    if($errors.Count){throw ($errors|Out-String)}
    foreach($name in $spec.Functions){
        $definition=$ast.Find({param($node) $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -ceq $name},$true)
        . ([scriptblock]::Create($definition.Extent.Text))
    }
}
$helpers=@('DqixA.cs','DqixB.cs','DqixC.cs','DqixD.cs')
foreach($name in $helpers){Text (Join-Path $run $name) ('public class '+[IO.Path]::GetFileNameWithoutExtension($name)+' {}');[IO.File]::Copy((Join-Path $run $name),(Join-Path $code $name))}
$native=Join-Path $run 'native.bin';Text $native 'native-source'
$checkpoint=Join-Path $inputs 'viewer-checkpoint.json';Text $checkpoint '{}'
$files=@(foreach($name in $helpers){$path=Join-Path $code $name;[pscustomobject]@{Path=('code\'+$name);SHA256=(Hash $path);Bytes=(Get-Item $path).Length}})
$files+=@([pscustomobject]@{Path='inputs\viewer-checkpoint.json';SHA256=(Hash $checkpoint);Bytes=(Get-Item $checkpoint).Length})
$manifest=[pscustomobject]@{Kind='dqix-validation-code-snapshot';SchemaVersion=1;DataWorkspace=$run;NativeWriteback=$false;CodeRelative='code';CheckpointRelative='inputs\viewer-checkpoint.json';
    CheckpointSHA256=(Hash $checkpoint);Helpers=$helpers;Files=$files;Inputs=@([pscustomobject]@{Path=$native;SHA256=(Hash $native);Bytes=(Get-Item $native).Length;Kind='native-inventory'})}
$path=Join-Path $root 'snapshot.json';Text $path ($manifest|ConvertTo-Json -Depth 8)
$expected=Hash $path;$none=[Threading.CancellationToken]::None
$state=Read-DqixValidationSnapshot $path $expected $run $none
Assert 'A pinned copied code tree validates' ($state.CodeDirectory -ieq $code)
Text (Join-Path $run 'DqixA.cs') 'concurrent-working-edit'
$state=Read-DqixValidationSnapshot $path $expected $run $none
Assert 'Working-tree edits do not change the copied snapshot' ($state.Files.Count -eq 5)
Text (Join-Path $code 'DqixA.cs') 'snapshot-edit'
Reject 'Copied source edits are still rejected' {Read-DqixValidationSnapshot $path $expected $run $none} 'Snapshot file changed'
Text (Join-Path $code 'DqixA.cs') 'public class DqixA {}'
Text $native 'changed-data'
Reject 'Original dataset changes are still rejected' {Read-DqixValidationSnapshot $path $expected $run $none} 'data input changed'
Text $native 'native-source'
[IO.File]::AppendAllText($path,' ')
Reject 'Manifest edits cannot silently rebind the snapshot' {Read-DqixValidationSnapshot $path $expected $run $none} 'manifest hash changed'
Text $path ($manifest|ConvertTo-Json -Depth 8);$expected=Hash $path
$originalPath=$manifest.Files[0].Path;$manifest.Files[0].Path='..\DqixA.cs';Text $path ($manifest|ConvertTo-Json -Depth 8);$badHash=Hash $path
Reject 'Snapshot file traversal is rejected' {Read-DqixValidationSnapshot $path $badHash $run $none} 'escapes'
$manifest.Files[0].Path=$originalPath;Text $path ($manifest|ConvertTo-Json -Depth 8);$expected=Hash $path
Reject 'A snapshot cannot silently change its dataset root' {Read-DqixValidationSnapshot $path $expected (Split-Path -Parent $run) $none} 'workspace mismatch'
$cancel=[Threading.CancellationTokenSource]::new();$cancel.Cancel()
try{Reject 'Snapshot verification observes cancellation' {Read-DqixValidationSnapshot $path $expected $run $cancel.Token} 'cancel'}finally{$cancel.Dispose()}
$startupFixture=Join-Path $run 'startup.ps1'
Text $startupFixture ('$helpers=@(''DqixA.cs'',''DqixB.cs'',''DqixC.cs''); $helpers += ''DqixD.cs''; throw ''must-not-execute''')
Assert 'Helper capture reads literal AST data without executing startup' (@(HelperNames $startupFixture).Count -eq 4)
Text $startupFixture ('$helpers=@(''DqixA.cs'',''DqixB.cs'',''DqixC.cs''); $helpers += (Get-Content ''never-read'')')
Reject 'Dynamic helper expressions are not executed during capture' {HelperNames $startupFixture} 'literal'
if($SnapshotManifest){
    $SnapshotManifest=[IO.Path]::GetFullPath($SnapshotManifest)
    $snapshotHash=[IO.File]::ReadAllText($SnapshotManifest+'.sha256').Trim()
    $actual=Read-DqixValidationSnapshot $SnapshotManifest $snapshotHash $PSScriptRoot $none
    $wpf=Join-Path ([Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()) 'WPF'
    Add-Type -Path @($actual.Manifest.Helpers|ForEach-Object {Join-Path $actual.CodeDirectory $_}) -ReferencedAssemblies @('System.Drawing','System.Windows.Forms','System.Core','System.Web.Extensions','System.Xml','System.Xml.Linq','System.Xaml',
        (Join-Path $wpf 'WindowsBase.dll'),(Join-Path $wpf 'PresentationCore.dll'),(Join-Path $wpf 'PresentationFramework.dll'),(Join-Path $wpf 'WindowsFormsIntegration.dll'),[Management.Automation.PSObject].Assembly.Location)
    foreach($folder in @($run,$code)){
        [void][IO.Directory]::CreateDirectory((Join-Path $folder 'apicula-latest-windows'))
        [IO.File]::Copy((Join-Path $actual.CodeDirectory 'apicula-latest-windows\apicula.exe'),(Join-Path $folder 'apicula-latest-windows\apicula.exe'))
        [IO.File]::Copy((Join-Path $actual.CodeDirectory 'DqixModelResources.cs'),(Join-Path $folder 'DqixModelResources.cs'))
        [IO.File]::Copy((Join-Path $actual.CodeDirectory 'src\DqixDesktop\Export\DqixExportRules.cs'),(Join-Path $folder 'src\DqixDesktop\Export\DqixExportRules.cs'))
    }
    Text (Join-Path $run 'DqixA.cs') 'public class DqixA {}'
    $library=[DqixViewerLibrary]::new([Management.Automation.PSObject[]]@(),[Management.Automation.PSObject[]]@(),$run,[string[]]@())
    $options=[DqixModelOptions]::new();$options.Workspace=$run;$options.CacheDirectory=Join-Path $run 'cache';$options.CodeDirectory=$code
    foreach($name in @($helpers)+@('DqixModelResources.cs','DqixLzDecompressor.cs','DqixAreaModelManifest.cs','DqixExportRules.cs')){$options.HelperHashes.Add($name,(Hash (Join-Path $code $name)))}
    $isolated=[DqixModelResources]::new($library,$options)
    $verify=[DqixModelResources].GetMethod('VerifyCode',[Reflection.BindingFlags]'Instance,NonPublic')
    $null=$verify.Invoke($isolated,[object[]]@($none))
    Assert 'Production verification accepts a pinned isolated code root' $true
    $optionsNormal=[DqixModelOptions]::new();$optionsNormal.Workspace=$run;$optionsNormal.CacheDirectory=Join-Path $run 'normal-cache'
    foreach($name in $options.HelperHashes.Keys){$optionsNormal.HelperHashes.Add($name,$options.HelperHashes[$name])}
    $normal=[DqixModelResources]::new($library,$optionsNormal);$null=$verify.Invoke($normal,[object[]]@($none))
    Text (Join-Path $run 'DqixA.cs') 'another-concurrent-working-edit'
    $null=$verify.Invoke($isolated,[object[]]@($none))
    Assert 'Production isolated verification ignores unrelated working edits' $true
    Reject 'Normal viewer verification still detects working-tree changes' {$verify.Invoke($normal,[object[]]@($none))} 'helper changed'
    Text (Join-Path $code 'DqixA.cs') 'tampered-pinned-code'
    Reject 'Production isolated verification still detects snapshot tampering' {$verify.Invoke($isolated,[object[]]@($none))} 'helper changed'
}
$checks|Export-Csv (Join-Path $run 'checks.csv') -NoTypeInformation
Write-Output "PASS: $($checks.Count) snapshot checks. Output: $run"
Clear-DqixTestRun -Path $run -Quiet
