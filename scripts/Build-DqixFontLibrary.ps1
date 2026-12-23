[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$EvidenceDirectory,
    [string]$RomRoot,
    [string]$OutputPath
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if(!$OutputPath){$OutputPath=Join-Path $PSScriptRoot 'FONT_MASK_LIBRARY'}
$root=$OutputPath
if(!$RomRoot){$RomRoot=Join-Path $PSScriptRoot 'UNPACKED\data'}
if(Test-Path $root){throw 'Font package already exists; never overwrite a sealed package.'}
$proof=Join-Path $EvidenceDirectory 'font-glyph-proof-20261013'
$next=Join-Path $EvidenceDirectory 'font-coverage-next'
$mapping=@{}; Import-Csv "$next\proportional-evidence\mapping.csv"|ForEach-Object {$mapping["$($_.Bank):$($_.Index)"]=$_}
$meanings=@{}; Import-Csv "$next\proportional-meanings-v2\entry-dispositions.csv"|ForEach-Object {$meanings["$($_.Bank):$($_.Index)"]=$_}
[void][IO.Directory]::CreateDirectory("$root\masks")
[void][IO.Directory]::CreateDirectory("$root\evidence")
$entries=[Collections.Generic.List[object]]::new()
function Add-Entry($row,[string]$bank,[int]$index,[string]$png,[bool]$metadataOnly,$meaning,[string]$label) {
    $metrics=[ordered]@{}
    foreach($p in $row.PSObject.Properties){
        if($p.Name -notin @('Png','ExistingMask','archivePath','indexedTile')){$metrics[$p.Name]=[string]$p.Value}
    }
    $relative='';$hash=''
    if(!$metadataOnly){
        $relative="masks\$bank-$('{0:D3}' -f $index).png"
        Copy-Item -LiteralPath $png -Destination (Join-Path $root $relative)
        $hash=(Get-FileHash -LiteralPath (Join-Path $root $relative)).Hash
    }
    $entries.Add([ordered]@{Id="$bank`:$index`:$($row.RawKeyHex)";Bank=$bank;Index=$index;RawKeyHex=$row.RawKeyHex;Width=[int]$row.Width;Height=[int]$row.Height;MetadataOnly=$metadataOnly;Png=$relative;SHA256=$hash;Label=$label;Meaning=$meaning;Metrics=$metrics})
}
foreach($row in Import-Csv "$proof\entries.csv"){
    $key="$($row.Bank):$($row.Index)";$m=$mapping[$key];$v=$meanings[$key]
    $meaning=[ordered]@{Status=$m.SemanticStatus;InputUnicode=$m.InputUnicode;InputKey=$m.RawKeyText;Description='';Role='';Confidence='';Lookup=$m.StringLookupDisposition;DuplicateIndices=$m.ExactDuplicateIndices}
    $label='Unresolved meaning'
    if($m.SemanticStatus -eq 'literal-input-key-proven'){$label="Verified ASCII input: $($m.RawKeyText)"}
    if($null -ne $v){
        $meaning.Description=$v.VisualDescription;$meaning.Role=$v.VerifiedRuntimeKeyRole;$meaning.Confidence=$v.Confidence
        $meaning.Status=$v.V2Category
        if($v.VisualDescription){$label="Description (not Unicode): $($v.VisualDescription)"}
        if($v.VerifiedRuntimeKeyRole){$label='Verified context-dependent input role'}
    }
    Add-Entry $row $row.Bank ([int]$row.Index) $row.Png ($row.MetadataOnly -eq 'True') $meaning $label
}
foreach($row in Import-Csv "$next\eight-proof\entries.csv"){
    Add-Entry $row 'f8' ([int]$row.index) $row.png $false ([ordered]@{Status='unresolved';Description=$row.keyMeaning;InputUnicode='';Role='';Confidence='';InputKey='';Lookup='ordered byte-pair lookup';DuplicateIndices=''}) $(if($row.blank -eq 'True'){'Blank mask; meaning unresolved'}else{'Unresolved meaning'})
}
$sources=@()
foreach($name in @('fi_s7.bin','fi_me.bin','fd_s7.bin','fd_me.bin','font_lv5.gp2')){
    $path=Join-Path $RomRoot "data\data\pack_lv5\$name"
    $sources+= [ordered]@{Path=$path;SHA256=(Get-FileHash (Join-Path $PSScriptRoot $path)).Hash}
}
$evidence=@()
foreach($item in @(@('coverage-report.json',"$next\coverage-report.json"),@('eight-report.json',"$next\eight-proof\report.json"),@('meanings-report.json',"$next\proportional-meanings-v2\report.json"),@('proportional-report.json',"$proof\report.json"))){
    $raw=Get-Content -LiteralPath $item[1] -Raw
    $originalHash=(Get-FileHash -LiteralPath $item[1]).Hash
    $raw=$raw.Replace($EvidenceDirectory.Replace('\','\\'),'historical-evidence').Replace($PSScriptRoot.Replace('\','\\'),'workspace')
    [IO.File]::WriteAllText("$root\evidence\$($item[0])",$raw,[Text.UTF8Encoding]::new($false))
    $evidence+= [ordered]@{Path="evidence\$($item[0])";SHA256=(Get-FileHash "$root\evidence\$($item[0])").Hash;OriginalReportSHA256=$originalHash}
}
$spacing=@(Import-Csv "$proof\spacing-records.csv")
$manifest=[ordered]@{SchemaVersion=1;Kind='white-transparent-occupancy-inspection-masks-not-game-colors';Region='USA/YDQE';PublicPin='63f616d3f5c9ed2542eb888f16ad7ab57403557d';EntryCount=539;PngCount=537;SpacingCount=127;PaletteStatus='DEFERRED; palette and display transparency unresolved';Coverage='Complete only for these three enumerated banks; not all game fonts or observed usage';Sources=$sources;Evidence=$evidence;Entries=$entries.ToArray();Spacing=$spacing}
if($entries.Count -ne 539 -or @($entries|Where-Object {!$_.MetadataOnly}).Count -ne 537 -or $spacing.Count -ne 127){throw 'Unexpected font package counts.'}
[IO.File]::WriteAllText("$root\manifest.json",($manifest|ConvertTo-Json -Depth 12),[Text.UTF8Encoding]::new($false))
$seal=[ordered]@{SchemaVersion=1;ManifestSHA256=(Get-FileHash "$root\manifest.json").Hash;Entries=539;PNGs=537;Spacing=127}
$seal|ConvertTo-Json|Set-Content "$root\seal.json" -Encoding UTF8
$seal
