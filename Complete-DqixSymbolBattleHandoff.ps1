<#
.SYNOPSIS
Writes a fresh corrected private handoff from pinned historical test receipts.
.DESCRIPTION
Reconstructs protected inputs from original absolute-path merge/navigation maps,
not from truncated historical handoff keys. Canonical workspace containment is
required before converting a path to a relative key. External local input paths
remain absolute. Every serialized key is read back, resolved, matched bijectively
to its original path/pin, and hashed before INCOMPLETE.txt is removed.
Historical receipts/package/exports remain immutable. Previous native/RGBA/viewer
test outcomes are referenced, not rerun or represented as freshly executed tests.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Workspace,
    [Parameter(Mandatory=$true)][string]$HistoricalHandoffRelative,
    [Parameter(Mandatory=$true)][string]$HistoricalHandoffSHA256,
    [Parameter(Mandatory=$true)][string]$FocusedRegressionRelative,
    [Parameter(Mandatory=$true)][string]$FocusedRegressionSHA256,
    [Parameter(Mandatory=$true)][string]$OutputRelative
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
. "$PSScriptRoot\DqixProtectedInputs.ps1"
$root=[IO.Path]::GetFullPath($Workspace).TrimEnd('\')
function Hash([string]$Path){(Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash}
function AssertHash([string]$Path,[string]$Pin){if((Hash $Path) -ine $Pin){throw "Pinned input changed: $Path"}}
function ReadMap($Object){
    $map=@{};foreach($property in $Object.PSObject.Properties){$map[$property.Name]=$property.Value}
    return $map
}
function WorkspacePath([string]$Relative){
    if([IO.Path]::IsPathRooted($Relative)){throw 'Producer input/output must be workspace-relative.'}
    Resolve-DqixProtectedInputPath $root $Relative
}
$historicalPath=WorkspacePath $HistoricalHandoffRelative
AssertHash $historicalPath $HistoricalHandoffSHA256
$historical=Get-Content -LiteralPath $historicalPath -Raw|ConvertFrom-Json
$receiptPins=ReadMap $historical.ReceiptHashes
foreach($path in $receiptPins.Keys){AssertHash (WorkspacePath $path) $receiptPins[$path]}
$mergePaths=@($receiptPins.Keys|Where-Object {$_ -like '*\merge-receipt.private.json'})
$navigationPaths=@($receiptPins.Keys|Where-Object {$_ -like '*\merged-navigation-*\completion.private.json'})
if($mergePaths.Count -ne 1 -or $navigationPaths.Count -ne 1){throw 'Exactly one pinned merge and hidden-navigation receipt required.'}
$merge=Get-Content -LiteralPath (WorkspacePath $mergePaths[0]) -Raw|ConvertFrom-Json
$navigation=Get-Content -LiteralPath (WorkspacePath $navigationPaths[0]) -Raw|ConvertFrom-Json
$expected=@{}
foreach($map in @((ReadMap $merge.ProtectedInputHashes),(ReadMap $navigation.ProtectedHashes))){
    foreach($path in $map.Keys){
        if($expected.ContainsKey($path) -and $expected[$path] -ine $map[$path]){throw 'Original protected input pins conflict.'}
        $expected[$path]=$map[$path]
    }
}
if($expected.Count -ne $historical.ProtectedFileCount){throw 'Original protected input union differs from historical count.'}
$corrected=ConvertTo-DqixProtectedInputMap $root $expected
$focusedPath=WorkspacePath $FocusedRegressionRelative
AssertHash $focusedPath $FocusedRegressionSHA256
$focused=Get-Content -LiteralPath $focusedPath -Raw|ConvertFrom-Json
if($focused.Status -ne 'passed' -or $focused.Scope -ne 'protected-input-path-serialization-only'){throw 'Focused path regression must pass.'}
$codeHashes=ReadMap $historical.CodeAndDocumentationHashes
foreach($path in $codeHashes.Keys){AssertHash (WorkspacePath $path) $codeHashes[$path]}
foreach($name in @('DqixProtectedInputs.ps1','Test-DqixProtectedInputs.ps1','Complete-DqixSymbolBattleHandoff.ps1')){
    $codeHashes[$name]=Hash (Join-Path $PSScriptRoot $name)
}
if($focused.HelperSHA256 -ine $codeHashes['DqixProtectedInputs.ps1']){throw 'Focused regression used different helper bytes.'}
$output=WorkspacePath $OutputRelative
if(!$OutputRelative.StartsWith('TEST_SYMBOLS\',[StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $output)){
    throw 'Corrected receipts require a fresh TEST_SYMBOLS child; never overwrite historical output.'
}
[void][IO.Directory]::CreateDirectory($output)
[IO.File]::WriteAllText("$output\INCOMPLETE.txt",'Receipt correction incomplete; do not approve.')
$handoff=ReadMap $historical
$handoff.ProtectedInputs=$corrected
$handoff.ProtectedInputPathFormat='workspace-relative-or-external-absolute-v1'
$handoff.ProtectedFileCount=$expected.Count
$handoff.CodeAndDocumentationHashes=$codeHashes
$handoff.HistoricalHandoff=@{Path=$HistoricalHandoffRelative;SHA256=$HistoricalHandoffSHA256;ProtectedInputMappingSuperseded=$true;HistoricalBytesUnchanged=$true}
$handoff.ReceiptCorrection=@{Kind='protected-input-path-serialization-only';OriginalPinnedMapSources=@($mergePaths[0],$navigationPaths[0]);PreviousFullTestsRepeated=$false;FocusedRegressionRelative=$FocusedRegressionRelative;FocusedRegressionSHA256=$FocusedRegressionSHA256;FocusedRegressionAssertions=$focused.Assertions;ExternalAbsolutePathsPreserved=$true;EverySerializedInputRehashed=$true}
$handoff.Status='complete-integrated-verified-candidate-protected-input-mapping-corrected-awaiting-parent-review'
$completionPath="$output\completion.private.json"
[IO.File]::WriteAllText($completionPath,($handoff|ConvertTo-Json -Depth 30),[Text.UTF8Encoding]::new($false))
$serialized=Get-Content -LiteralPath $completionPath -Raw|ConvertFrom-Json
$verified=Confirm-DqixSerializedProtectedInputs $root (ReadMap $serialized.ProtectedInputs) $expected
foreach($path in (ReadMap $serialized.CodeAndDocumentationHashes).Keys){AssertHash (WorkspacePath $path) $serialized.CodeAndDocumentationHashes.$path}
AssertHash $historicalPath $HistoricalHandoffSHA256
$report=[ordered]@{
    Status='passed-protected-input-serialization-correction'
    CompletionRelative=$OutputRelative+'\completion.private.json';CompletionSHA256=Hash $completionPath
    ProtectedInputsValidatedAfterReadback=$verified.Count
    WorkspaceRelativeProtectedInputs=$verified.WorkspaceRelative;ExternalAbsoluteProtectedInputs=$verified.ExternalAbsolute
    InvalidSerializedKeys=0;LostOriginalPaths=0;PinMismatches=0
    OriginalProtectedMapFingerprintsPreserved=$true;HistoricalHandoffSHA256=$HistoricalHandoffSHA256
    PackageRelative=$serialized.PackageRelative;ManifestSHA256=$serialized.ManifestSHA256
    FocusedRegressionRelative=$FocusedRegressionRelative;FocusedRegressionSHA256=$FocusedRegressionSHA256;FocusedRegressionAssertions=$focused.Assertions
    CodeFingerprints=$codeHashes
    FullNativePixelViewerTestsRepeated=$false;LauncherActivationPerformed=$false;HistoricalFilesModified=$false
}
[IO.File]::WriteAllText("$output\report.private.json",($report|ConvertTo-Json -Depth 12),[Text.UTF8Encoding]::new($false))
$readReport=Get-Content -LiteralPath "$output\report.private.json" -Raw|ConvertFrom-Json
AssertHash $completionPath $readReport.CompletionSHA256
if($readReport.ProtectedInputsValidatedAfterReadback -ne $expected.Count -or $readReport.InvalidSerializedKeys -ne 0){throw 'Serialized correction report differs.'}
[IO.File]::Delete("$output\INCOMPLETE.txt")
[pscustomobject]@{
    Status=$report.Status;ProtectedInputs=$verified.Count;ExternalAbsoluteInputs=$verified.ExternalAbsolute
    CompletionRelative=$report.CompletionRelative;CompletionSHA256=$report.CompletionSHA256
    ReportRelative=$OutputRelative+'\report.private.json';ReportSHA256=Hash "$output\report.private.json"
}
