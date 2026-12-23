<#
.SYNOPSIS
Writes a fresh protected-input record for the diagnostic symbol package, refreshing only the pins
whose bytes moved for a recorded, deliberate reason.

.DESCRIPTION
The 2026-10-14 receipt pins 329 protected inputs. Commit 1c1c20c (2026-10-15 22:58:15 -0600,
"Add display dark mode and a hidden launcher to the texture viewer") rewrote the launcher pair those
records guard, so two pins no longer describe the bytes on disk. Rewriting the historical receipt in
place would falsify the four other receipts that hash-pin it, so this script reads the historical
receipt and never writes to it: it re-asserts the receipt's and the manifest's bytes before and
after, writes a *fresh* sibling record, and carries the superseded pins, their old and new values,
and why they moved.

It refuses to run unless the drift is exactly the expected key set carrying exactly the expected old
pins, unless the historical package receipt and manifest are exactly the bytes that were pinned, and
unless every one of the other 327 pins still matches the bytes on disk. Nothing here is a palette,
context, identity or package change; only launcher pins move.

.NOTES
Private. Writes into a fresh folder only and never overwrites recorded output.
#>
[CmdletBinding()]
param(
    [string]$Workspace,
    [string]$SourcePackageRelative='SYMBOL_LIBRARY_DIAGNOSTIC_20261014_H',
    [string]$SourceReceiptSHA256='F14851C95367A4A8826672FAF35AC78E9931860140DC50552DFC1E4B55DF8C47',
    [string]$SourceManifestSHA256='1AE3776EBE13FAC099E09F92A9D37FCED4E87545FAFCA3728E1D3576F11EB573',
    [string]$OutputFolderRelative='SYMBOL_LIBRARY_DIAGNOSTIC_20261014_H_RECEIPT_REFRESH_20261016'
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
. "$PSScriptRoot\DqixProtectedInputs.ps1"
if([string]::IsNullOrWhiteSpace($Workspace)){$Workspace = (Split-Path -Parent $PSScriptRoot)}
$root=[IO.Path]::GetFullPath($Workspace).TrimEnd('\')
function Hash([string]$Path){(Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash}
function WorkspacePath([string]$Relative){
    if([IO.Path]::IsPathRooted($Relative)){throw 'Producer input/output must be workspace-relative.'}
    return (Resolve-DqixProtectedInputPath $root $Relative)
}
function ReadMap($Object){
    $map=@{}
    foreach($property in $Object.PSObject.Properties){if($map.ContainsKey($property.Name)){throw "Duplicate serialized key: $($property.Name)"};$map[$property.Name]=$property.Value}
    return $map
}

# The exactly-two inputs whose bytes moved after the record was taken, and the pins they carried.
$expectedSuperseded=[ordered]@{
    'Open-DqixTextureViewer.cmd'='0D8AB6D10CE7F6E58124A50AF937C51835A51BED136AFE5FD2340ED277F3917E'
    'Start-DqixTextureViewer.ps1'='6BB2EBFEDE78254E3981D95D95D52273AB2EE204DEB412D775A392D40205C94B'
}
$reason='Commit 1c1c20c (2026-10-15 22:58:15 -0600, "Add display dark mode and a hidden launcher to the texture viewer") rewrote the launcher pair that this record guards, after the record was taken. No package, manifest, source, proof or evidence byte moved, and no palette, context or identity changed.'

$receiptRelative="$SourcePackageRelative\verification.json"
$manifestRelative="$SourcePackageRelative\manifest.json"
$receiptPath=WorkspacePath $receiptRelative
$manifestPath=WorkspacePath $manifestRelative
if((Hash $receiptPath) -ine $SourceReceiptSHA256){throw 'Historical receipt bytes are not the pinned bytes.'}
if((Hash $manifestPath) -ine $SourceManifestSHA256){throw 'Historical manifest bytes are not the pinned bytes.'}
$historical=Get-Content -LiteralPath $receiptPath -Raw|ConvertFrom-Json
if($historical.ManifestSHA256 -ine $SourceManifestSHA256){throw 'Historical receipt does not pin this manifest.'}
if($historical.PackageRelative -cne $SourcePackageRelative){throw 'Historical receipt belongs to a different package.'}
$pinned=ReadMap $historical.ProtectedInputs

# Rehash every serialized input: resolve the key, require the file, compare the bytes.
$current=@{}
foreach($key in $pinned.Keys){
    $path=Resolve-DqixProtectedInputPath $root $key
    if(![IO.File]::Exists($path)){throw "Protected input is missing from disk: $key"}
    $current[$key]=Hash $path
}
$drifted=@($pinned.Keys|Where-Object {$current[$_] -ine $pinned[$_]})
$refreshedKeys=@($expectedSuperseded.Keys)
if($drifted.Count -ne $refreshedKeys.Count){throw "Expected exactly $($refreshedKeys.Count) drifted pins, found $($drifted.Count): $($drifted -join ', ')"}
foreach($key in $refreshedKeys){
    if(!$pinned.ContainsKey($key)){throw "Expected the record to pin a superseded input it does not: $key"}
    if($drifted -cnotcontains $key){throw "Expected a superseded input whose bytes have not moved: $key"}
    if($pinned[$key] -ine $expectedSuperseded[$key]){throw "Superseded pin for $key is not the recorded historical value."}
    if($current[$key] -ieq $pinned[$key]){throw "Superseded input did not move: $key"}
}
$unchanged=$pinned.Count-$refreshedKeys.Count
if($unchanged -ne 327){throw "Expected 327 unchanged pins, counted $unchanged."}

# The refreshed map: identical keys, two pins replaced by the bytes on disk.
$refreshed=@{}
foreach($key in $pinned.Keys){$refreshed[$key]=$(if($expectedSuperseded.Contains($key)){$current[$key]}else{$pinned[$key]})}
$serialized=[ordered]@{}
foreach($key in ($pinned.Keys|Sort-Object)){$serialized[$key]=$refreshed[$key]}

# The refreshed receipt: the historical record verbatim, with the refreshed map and a correction block.
$supersededList=[Collections.Generic.List[object]]::new()
foreach($key in $refreshedKeys){$supersededList.Add([ordered]@{Key=$key;Pinned=$expectedSuperseded[$key];Current=$current[$key]})}
$refreshedReceipt=[ordered]@{}
foreach($property in $historical.PSObject.Properties){$refreshedReceipt[$property.Name]=$property.Value}
$refreshedReceipt['ProtectedInputs']=$serialized
$refreshedReceipt['RecordStatus']='refreshed-protected-input-pins-launcher-pair-superseded-package-bytes-unchanged'
$refreshedReceipt['ProtectedInputRecordCorrection']=[ordered]@{
    Kind='protected-input-record-refresh-changed-launcher-pair-only'
    RefreshedRelative="$OutputFolderRelative\verification.private.json"
    Supersedes=$receiptRelative
    HistoricalReceipt=[ordered]@{Path=$receiptRelative;SHA256=$SourceReceiptSHA256;BytesUnchanged=$true;ProtectedMappingSuperseded=$true}
    HistoricalManifest=[ordered]@{Path=$manifestRelative;SHA256=$SourceManifestSHA256;BytesUnchanged=$true}
    SupersededPins=$supersededList.ToArray()
    UnchangedPins=$unchanged
    AddedKeys=0;RemovedKeys=0;RelocatedKeys=0
    Reason=$reason
    EverySerializedInputRehashed=$true
    PreviousFullTestsRepeated=$false
    PackageBytesChanged=0
    PaletteAdmissionsAdded=0
}

$output=WorkspacePath $OutputFolderRelative
if(Test-Path -LiteralPath $output){throw 'Refreshed records require a fresh folder; never overwrite recorded output.'}
[void][IO.Directory]::CreateDirectory($output)
[IO.File]::WriteAllText("$output\INCOMPLETE.txt",'Record refresh incomplete; do not approve.')
$recordPath="$output\verification.private.json"
[IO.File]::WriteAllText($recordPath,($refreshedReceipt|ConvertTo-Json -Depth 25),[Text.UTF8Encoding]::new($false))

# Read back and verify every refreshed pin against the bytes on disk, plus the historical bytes.
$readback=Get-Content -LiteralPath $recordPath -Raw|ConvertFrom-Json
$readbackMap=ReadMap $readback.ProtectedInputs
if($readbackMap.Count -ne $pinned.Count){throw 'Refreshed record changed the serialized input count.'}
$expectedAbsolute=@{}
foreach($key in $readbackMap.Keys){$expectedAbsolute[(Resolve-DqixProtectedInputPath $root $key)]=$current[$key]}
$validation=Confirm-DqixSerializedProtectedInputs $root $readbackMap $expectedAbsolute
if((Hash $receiptPath) -ine $SourceReceiptSHA256){throw 'Historical receipt bytes moved during the refresh.'}
if((Hash $manifestPath) -ine $SourceManifestSHA256){throw 'Historical manifest bytes moved during the refresh.'}
$correction=$readback.ProtectedInputRecordCorrection
if($correction.Kind -cne 'protected-input-record-refresh-changed-launcher-pair-only' -or @($correction.SupersededPins).Count -ne 2 -or $correction.UnchangedPins -ne 327){throw 'Refreshed correction block differs after read back.'}
$report=[ordered]@{
    Status='refreshed-protected-input-record-launcher-pair-only'
    RecordRelative="$OutputFolderRelative\verification.private.json"
    RecordSHA256=Hash $recordPath
    HistoricalReceiptRelative=$receiptRelative;HistoricalReceiptSHA256=$SourceReceiptSHA256;HistoricalReceiptBytesUnchanged=$true
    HistoricalManifestRelative=$manifestRelative;HistoricalManifestSHA256=$SourceManifestSHA256;HistoricalManifestBytesUnchanged=$true
    ProtectedInputs=$validation.Count;WorkspaceRelativeInputs=$validation.WorkspaceRelative;ExternalAbsoluteInputs=$validation.ExternalAbsolute
    RefreshedPins=@($correction.SupersededPins)
    UnchangedPins=$correction.UnchangedPins;AddedKeys=0;RemovedKeys=0;RelocatedKeys=0
    Reason=$reason
    PackageRelative=$SourcePackageRelative;ManifestSHA256=$SourceManifestSHA256
    VerifyCommand="Test-DqixSymbolDiagnostics.ps1 -PackageRelative $SourcePackageRelative -ManifestSHA256 $SourceManifestSHA256 -RecordRelative $OutputFolderRelative\verification.private.json"
    PaletteAdmissionsAdded=0;PackageBytesWritten=0;LauncherActivated=$false
}
[IO.File]::WriteAllText("$output\report.private.json",($report|ConvertTo-Json -Depth 12),[Text.UTF8Encoding]::new($false))
$readReport=Get-Content -LiteralPath "$output\report.private.json" -Raw|ConvertFrom-Json
if($readReport.RecordSHA256 -ine (Hash $recordPath)){throw 'Refreshed report does not pin the refreshed record.'}
[IO.File]::Delete("$output\INCOMPLETE.txt")
[pscustomobject]@{
    Status=$report.Status
    RecordRelative=$report.RecordRelative
    RecordSHA256=$report.RecordSHA256
    ReportRelative="$OutputFolderRelative\report.private.json"
    ReportSHA256=Hash "$output\report.private.json"
    RefreshedPins=(@($correction.SupersededPins|ForEach-Object{"$($_.Key) $($_.Pinned.Substring(0,16)) -> $($_.Current.Substring(0,16))"}) -join '; ')
    UnchangedPins=$correction.UnchangedPins
    VerifyCommand=$report.VerifyCommand
}
