[CmdletBinding()]
param(
    [string]$Workspace,
    [Parameter(Mandatory=$true)][string]$CheckpointPath,
    [Parameter(Mandatory=$true)][string]$BaselineModelResults,
    [Parameter(Mandatory=$true)][string]$OutputDirectory
)
# [CmdletBinding()] leaves $PSScriptRoot empty in param() defaults under -File.
if(!$Workspace){$Workspace = (Split-Path -Parent $PSScriptRoot)}
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$Workspace=[IO.Path]::GetFullPath($Workspace).TrimEnd('\')
function LocalPath([string]$Path){
    if(!$Path -or $Path.StartsWith('\\') -or $Path.IndexOf([char]0) -ge 0){throw 'Explicit local workspace paths are required.'}
    if(![IO.Path]::IsPathRooted($Path)){$Path=Join-Path $Workspace $Path}
    $full=[IO.Path]::GetFullPath($Path)
    if(!$full.StartsWith($Workspace+'\',[StringComparison]::OrdinalIgnoreCase) -or $full.IndexOf(':',2) -ge 0){throw "Path escapes workspace: $Path"}
    $current=$full
    while($current){
        if((Test-Path -LiteralPath $current) -and ((Get-Item -LiteralPath $current -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "Reparse point is prohibited: $current"}
        if($current -eq $Workspace){break}
        $current=[IO.Path]::GetDirectoryName($current)
    }
    return $full
}
$output=LocalPath $OutputDirectory
foreach($protected in @('UNPACKED','TEXTURE_EXPORT','TEXTURE_LIBRARY_V2','FONT_MASK_LIBRARY','VIEWER_USER_DATA')){
    $root=Join-Path $Workspace $protected
    if($output -eq $root -or $output.StartsWith($root+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Output must not be in a protected input directory.'}
}
if(Test-Path -LiteralPath $output){throw 'Use a fresh proof output directory.'}
[IO.Directory]::CreateDirectory($output)|Out-Null
$helper=LocalPath 'DqixAssetContainers.cs'
$helperHash=(Get-FileHash -LiteralPath $helper).Hash
Add-Type -Path $helper
Add-Type -Path (Join-Path ([Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()) 'Microsoft.VisualBasic.dll')
$checks=[Collections.Generic.List[object]]::new()
$proofs=[Collections.Generic.List[object]]::new()
$protectedHashes=@{}
function Assert([string]$Name,[bool]$Passed){
    if(!$Passed){throw "FAIL: $Name"}
    $checks.Add([pscustomobject]@{Name=$Name;Passed=$true})
}
function Reject([string]$Name,[scriptblock]$Action,[string]$Pattern){
    $message=''
    try{& $Action|Out-Null}catch{$message=$_.Exception.ToString()}
    Assert $Name ($message -match $Pattern)
}
function Remember([string]$Path){
    if(!$protectedHashes.ContainsKey($Path)){$protectedHashes[$Path]=(Get-FileHash -LiteralPath $Path).Hash}
}
function SyntheticNarc([byte[][]]$Members){
    $stream=[IO.MemoryStream]::new()
    $writer=[IO.BinaryWriter]::new($stream)
    try{
        $payload=0;foreach($member in $Members){$payload+=$member.Length}
        $fat=12+8*$Members.Count
        $writer.Write([Text.Encoding]::ASCII.GetBytes('NARC'))
        $writer.Write([uint16]0xfffe);$writer.Write([uint16]0x100)
        $writer.Write([uint32](16+$fat+8+8+$payload));$writer.Write([uint16]16);$writer.Write([uint16]3)
        $writer.Write([Text.Encoding]::ASCII.GetBytes('BTAF'));$writer.Write([uint32]$fat)
        $writer.Write([uint16]$Members.Count);$writer.Write([uint16]0)
        $cursor=0;foreach($member in $Members){$writer.Write([uint32]$cursor);$cursor+=$member.Length;$writer.Write([uint32]$cursor)}
        $writer.Write([Text.Encoding]::ASCII.GetBytes('BTNF'));$writer.Write([uint32]8)
        $writer.Write([Text.Encoding]::ASCII.GetBytes('GMIF'));$writer.Write([uint32](8+$payload))
        foreach($member in $Members){$writer.Write($member)}
        $writer.Flush();return ,$stream.ToArray()
    }finally{$writer.Dispose();$stream.Dispose()}
}
$token=[Threading.CancellationToken]::None
$model=[byte[]]::new(16);[Array]::Copy([Text.Encoding]::ASCII.GetBytes('BMD0'),$model,4)
$other=[byte[]]::new(8)
$synthetic=SyntheticNarc ([byte[][]]@($other,$model))
$match=[DqixAssetContainers]::FindUniqueNarcMember($synthetic,$model,$token)
Assert 'Unique exact native member is identified by index and absolute range' ($match.Index -eq 1 -and $match.Length -eq 16 -and $match.Offset -eq 68)
$duplicates=SyntheticNarc ([byte[][]]@($model,$model))
Reject 'Duplicate exact members are rejected, not selected by ordinal' {[DqixAssetContainers]::FindUniqueNarcMember($duplicates,$model,$token)} 'Ambiguous'
$changed=[byte[]]$model.Clone();$changed[15]=1
Reject 'Similar member with changed payload is rejected' {[DqixAssetContainers]::FindUniqueNarcMember($synthetic,$changed,$token)} 'not an exact member'
$bad=[byte[]]$synthetic.Clone();$bad[6]=2
Reject 'Unsupported wrapper version is rejected' {[DqixAssetContainers]::FindUniqueNarcMember($bad,$model,$token)} 'supported NARC'
$bad=[byte[]]$synthetic.Clone();$bad[8]=0
Reject 'Inconsistent wrapper length is rejected' {[DqixAssetContainers]::FindUniqueNarcMember($bad,$model,$token)} 'header/length'
$bad=[byte[]]$synthetic.Clone();$bad[36]=0
Reject 'Overlapping member ranges are rejected' {[DqixAssetContainers]::FindUniqueNarcMember($bad,$model,$token)} 'Overlapping|overlap'
Reject 'Unknown external relationship is not accepted' {[DqixAssetContainers]::FindUniqueNarcMember($model,$model,$token)} 'supported NARC'
Reject 'Non-model payload cannot authorize a relationship' {[DqixAssetContainers]::FindUniqueNarcMember($synthetic,$other,$token)} 'native model payload'
$cts=[Threading.CancellationTokenSource]::new();$cts.Cancel()
try{Reject 'Cancellation is checked before parsing' {[DqixAssetContainers]::FindUniqueNarcMember($synthetic,$model,$cts.Token)} 'cancel'}finally{$cts.Dispose()}
$checkpoint=LocalPath $CheckpointPath
$baseline=LocalPath $BaselineModelResults
Remember $checkpoint;Remember $baseline
$cp=Get-Content -LiteralPath $checkpoint -Raw|ConvertFrom-Json
$occurrences=LocalPath (Join-Path $cp.ManifestDirectory 'occurrences.csv')
Remember $occurrences
$targets=@{}
foreach($row in (Import-Csv -LiteralPath $baseline|Where-Object FailureClass -eq 'source-wrapper')){
    $key=$row.OriginalId+[char]0+$row.Source
    if($targets.ContainsKey($key)){throw 'Ambiguous baseline source group.'}
    $targets[$key]=$row
}
Assert 'Baseline has rejected source contexts to verify' ($targets.Count -gt 0)
$parser=[Microsoft.VisualBasic.FileIO.TextFieldParser]::new($occurrences)
$parser.TextFieldType='Delimited';$parser.SetDelimiters(',');$parser.HasFieldsEnclosedInQuotes=$true;$parser.TrimWhiteSpace=$false
$seen=@{}
try{
    $headers=$parser.ReadFields();$columns=@{}
    for($i=0;$i -lt $headers.Length;$i++){$columns[$headers[$i]]=$i}
    foreach($name in @('OriginalId','Source','SourcePath','SourceSHA256','ReplacementMetadata')){
        Assert "Required provenance column: $name" $columns.ContainsKey($name)
    }
    while(!$parser.EndOfData){
        $row=$parser.ReadFields()
        if($row.Length -ne $headers.Length){throw 'Occurrence CSV row shape differs from its header.'}
        $key=$row[$columns['OriginalId']]+[char]0+$row[$columns['Source']]
        if(!$targets.ContainsKey($key) -or $seen.ContainsKey($key)){continue}
        $seen[$key]=$true;$target=$targets[$key]
        $meta=$row[$columns['ReplacementMetadata']]|ConvertFrom-Json
        $source=LocalPath $row[$columns['SourcePath']]
        $native=LocalPath $meta.DecodedRelativePath
        Remember $source;Remember $native
        Assert "Source bytes match baseline and occurrence: $($target.ContextId)" ($protectedHashes[$source] -ieq $target.SourceSHA256 -and $protectedHashes[$source] -ieq $row[$columns['SourceSHA256']])
        Assert "Native bytes match baseline and metadata: $($target.ContextId)" ($protectedHashes[$native] -ieq $target.NativeSHA256 -and $protectedHashes[$native] -ieq $meta.DecodedSHA256)
        $wrapper=$meta.PSObject.Properties['WrapperChain']
        Assert "Existing metadata has no claimed wrapper: $($target.ContextId)" (!$wrapper -or !$wrapper.Value)
        $original=[IO.File]::ReadAllBytes($source);$decoded=[IO.File]::ReadAllBytes($native)
        $member=[DqixAssetContainers]::FindUniqueNarcMember($original,$decoded,$token)
        Assert "Unique source-bound native membership proved: $($target.ContextId)" ($member.Length -eq $decoded.Length)
        $proofs.Add([pscustomobject]@{ContextId=$target.ContextId;OriginalId=$target.OriginalId;Source=$target.Source;SourcePath=$source;SourceSHA256=$protectedHashes[$source];NativePath=$native;NativeSHA256=$protectedHashes[$native];Type='NARC';Index=$member.Index;Offset=$member.Offset;Length=$member.Length;Binding='Unique exact member bytes, no filename or ordinal inference';ContextIdentityChanged=$false})
        if($seen.Count -eq $targets.Count){break}
    }
}finally{$parser.Close()}
Assert 'Every rejected source context received an exact original-member proof' ($proofs.Count -eq $targets.Count)
foreach($path in $protectedHashes.Keys){Assert "Protected input unchanged: $path" ((Get-FileHash -LiteralPath $path).Hash -eq $protectedHashes[$path])}
Assert 'Helper did not change during proof execution' ((Get-FileHash -LiteralPath $helper).Hash -eq $helperHash)
$proofs|Export-Csv -LiteralPath (Join-Path $output 'source-relationship-proofs.csv') -NoTypeInformation -Encoding UTF8
[pscustomobject]@{Status='verified-source-membership';Checks=$checks.Count;Contexts=$proofs.Count;UniqueNativePayloads=@($proofs.NativeSHA256|Select-Object -Unique).Count;HelperSHA256=$helperHash;Tests=$checks;Proofs=$proofs;ProtectedInputHashes=$protectedHashes;Qualification='Original NARC membership only; downstream geometry, material binding and rendering are not inferred.'}|
    ConvertTo-Json -Depth 6|Set-Content -LiteralPath (Join-Path $output 'completion.json') -Encoding UTF8
Write-Output "PASS: $($checks.Count) checks; $($proofs.Count) exact source relationships. Receipt: $(Join-Path $output 'completion.json')"
