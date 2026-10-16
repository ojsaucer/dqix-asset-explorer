<#
.SYNOPSIS
Packages explicit source-bound symbol evidence; never resolves or guesses palettes.
.DESCRIPTION
Input manifest uses schema v1. Context Png paths are workspace-relative independent
PNG artifacts. ProofPath binds an independent proof receipt; no manifest flag alone
authorizes a game-color preview. Actual producers must supply approved static proof.
SyntheticFixture must be true for fixtures. Output is a fresh workspace-relative
package. This script does not read/write ROMs or activate viewer checkpoints.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Workspace,
    [Parameter(Mandatory=$true)][string]$SourceEvidenceManifestRelative,
    [Parameter(Mandatory=$true)][string]$SourceEvidenceManifestSHA256,
    [Parameter(Mandatory=$true)][string]$PackageRelative,
    [string[]]$AdditionalHelperPaths=@()
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
& "$PSScriptRoot\Initialize-DqixSymbolsHelpers.ps1" -AdditionalHelperPaths $AdditionalHelperPaths
$workspacePath=[IO.Path]::GetFullPath($Workspace)
$inputPath=[DqixSymbolLibrary]::RelativeFile($workspacePath,$SourceEvidenceManifestRelative)
if([DqixSymbolLibrary]::Hash($inputPath) -ine $SourceEvidenceManifestSHA256){throw 'Source evidence manifest hash changed.'}
$serializer=[Web.Script.Serialization.JavaScriptSerializer]::new()
$serializer.MaxJsonLength=16*1024*1024
$manifest=$serializer.Deserialize([IO.File]::ReadAllText($inputPath),[DqixSymbolManifest])
$rawManifest=$serializer.DeserializeObject([IO.File]::ReadAllText($inputPath))
$output=[DqixSymbolLibrary]::RelativeFile($workspacePath,$PackageRelative)
if(Test-Path -LiteralPath $output){throw 'Symbol package already exists; never overwrite inputs/packages.'}
foreach($relative in @('UNPACKED','FONT_MASK_LIBRARY','TEXTURE_LIBRARY','TEXTURE_LIBRARY_V2.work','VIEWER_USER_DATA')){
    $protected=Join-Path $workspacePath $relative
    if($output -ieq $protected -or $output.StartsWith($protected+'\',[StringComparison]::OrdinalIgnoreCase) -or $protected.StartsWith($output+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Package overlaps protected inputs/owner state.'}
}
if($output.IndexOf('\session-state\',[StringComparison]::OrdinalIgnoreCase) -ge 0){throw 'Package must be persistent outside session state.'}
foreach($file in @($manifest.Sources)+@($manifest.Evidence)){
    $path=[DqixSymbolLibrary]::RelativeFile($workspacePath,$file.Path)
    if($path.StartsWith($output+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Package overlaps source/evidence inputs.'}
}
foreach($entry in $manifest.Entries){foreach($context in $entry.Contexts){
    foreach($relative in @($context.Png,$context.ProofPath)){
        if(([DqixSymbolLibrary]::RelativeFile($workspacePath,$relative)).StartsWith($output+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Package overlaps preview/proof inputs.'}
    }
}}
$destination=$output
$candidateRelative=$PackageRelative+'-building-'+[guid]::NewGuid().ToString('N')
$output=[DqixSymbolLibrary]::RelativeFile($workspacePath,$candidateRelative)
[void][IO.Directory]::CreateDirectory($output)
$marker=Join-Path $output 'INCOMPLETE.txt'
[IO.File]::WriteAllText($marker,'Package incomplete; do not use.')
try {
    [void][IO.Directory]::CreateDirectory((Join-Path $output 'images'))
    $i=0
    $entryIndex=0
    foreach($entry in $manifest.Entries){
    $contextIndex=0
    foreach($context in $entry.Contexts){
        $source=[DqixSymbolLibrary]::RelativeFile($workspacePath,$context.Png)
        if([DqixSymbolLibrary]::Hash($source) -ine $context.SHA256){throw 'Independent PNG hash changed.'}
        $name="images\symbol-$('{0:D4}' -f $i).png";$i++
        [IO.File]::WriteAllBytes((Join-Path $output $name),[IO.File]::ReadAllBytes($source))
        $context.Png=$name
        $rawManifest['Entries'][$entryIndex]['Contexts'][$contextIndex]['Png']=$name
        $contextIndex++
    }
    $entryIndex++
    }
    if([DqixSymbolLibrary]::Hash($inputPath) -ine $SourceEvidenceManifestSHA256){throw 'Source evidence manifest changed during build.'}
    $manifestPath=Join-Path $output 'manifest.json'
    [IO.File]::WriteAllText($manifestPath,$serializer.Serialize($rawManifest),[Text.UTF8Encoding]::new($false))
    $hash=[DqixSymbolLibrary]::Hash($manifestPath)
    [IO.File]::Delete($marker)
    $library=[DqixSymbolLibrary]::new($workspacePath,$candidateRelative,$hash,$null)
    foreach($entry in $manifest.Entries){foreach($context in $entry.Contexts){
        $image=$library.ReadNative($entry.Id,$context.Id,$true);$image.Dispose()
    }}
    $seal=[ordered]@{SchemaVersion=1;Status='verified-source-bound-symbol-package';ManifestSHA256=$hash;SourceEvidenceManifestSHA256=$SourceEvidenceManifestSHA256;Entries=$manifest.Entries.Length;Contexts=$i;SyntheticFixture=$manifest.SyntheticFixture;NativeReplacementReady=$false}
    [IO.File]::WriteAllText((Join-Path $output 'verification.json'),($seal|ConvertTo-Json),[Text.UTF8Encoding]::new($false))
    [IO.File]::Delete($marker)
    if(Test-Path -LiteralPath $destination){throw 'Symbol package appeared during build; never overwrite it.'}
    [IO.Directory]::Move($output,$destination)
    [pscustomobject]$seal
}catch{
    [IO.File]::WriteAllText($marker,'Package incomplete; validation failed: '+$_.Exception.Message)
    throw
}
