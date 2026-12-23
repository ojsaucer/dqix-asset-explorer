[CmdletBinding()]
param(
    [string]$Workspace,
    [string]$SourcePackageRelative='SYMBOL_LIBRARY_MERGED_BATTLE_CONTEXTS_20261014_F',
    [string]$SourceManifestSHA256='FFD0A9F7C43512DCCFE522063079EE22DCB200BB8FD648238608027F9E6C4D28',
    [string]$PackageRelative='SYMBOL_LIBRARY_DIAGNOSTIC_20261014_H'
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if(!$Workspace){$Workspace = (Split-Path -Parent $PSScriptRoot)}
& "$PSScriptRoot\Initialize-DqixSymbolsHelpers.ps1"
. "$PSScriptRoot\DqixProtectedInputs.ps1"
$root=[IO.Path]::GetFullPath($Workspace).TrimEnd('\')
$source=[DqixSymbolLibrary]::new($root,$SourcePackageRelative,$SourceManifestSHA256,$null)
$out=[DqixSymbolLibrary]::RelativeFile($root,$PackageRelative)
if(Test-Path -LiteralPath $out){throw 'Never overwrite an existing package.'}
if($PackageRelative -notmatch '^SYMBOL_LIBRARY_[A-Za-z0-9_-]+$'){throw 'Candidate must be a new top-level SYMBOL_LIBRARY package.'}
$json=[Web.Script.Serialization.JavaScriptSerializer]::new();$json.MaxJsonLength=16777216
$raw=$json.DeserializeObject($source.SourceManifestJson)
$protected=@{}
foreach($file in @($source.Manifest.Sources)+@($source.Manifest.Evidence)){
    $protected[[DqixSymbolLibrary]::RelativeFile($root,$file.Path)]=$file.SHA256
}
foreach($entry in $source.Manifest.Entries){foreach($context in $entry.Contexts){
    $protected[[DqixSymbolLibrary]::RelativeFile($root,$context.ProofPath)]=$context.ProofSHA256
}}
foreach($file in Get-ChildItem -LiteralPath (Join-Path $root $SourcePackageRelative) -File -Recurse){
    $protected[$file.FullName]=(Get-FileHash -LiteralPath $file.FullName).Hash
}
foreach($name in @('Open-DqixTextureViewer.cmd','Start-DqixTextureViewer.ps1')){
    $path=Join-Path $root $name;
    if(!(Test-Path -LiteralPath $path)){ $cand=Join-Path (Join-Path (Join-Path $root 'src\DqixDesktop') 'Launchers') $name; if(Test-Path -LiteralPath $cand){ $path=$cand } }
    $protected[$path]=(Get-FileHash -LiteralPath $path).Hash
}
# Include frozen proof receipts' original absolute inputs, including external decomp paths.
foreach($receipt in @(
    'TEXTURE_LIBRARY_V2.work\battle-palettes-20261014\proof-v1\subset-proof.private\protected-hashes.private.csv',
    'TEXTURE_LIBRARY_V2.work\UI-symbolpalette-20261014\private-proof\protected-source-hashes.private.csv')){
    foreach($row in Import-Csv -LiteralPath (Join-Path $root $receipt)){
        if($row.PSObject.Properties['Path'] -and [IO.Path]::IsPathRooted($row.Path) -and (Test-Path -LiteralPath $row.Path -PathType Leaf)){
            if([IO.Path]::GetDirectoryName($row.Path).TrimEnd('\') -ieq $root -and
                [IO.Path]::GetExtension($row.Path) -in @('.cs','.ps1','.md')){continue}
            $protected[[IO.Path]::GetFullPath($row.Path)]=(Get-FileHash -LiteralPath $row.Path).Hash
        }
    }
}
$map=ConvertTo-DqixProtectedInputMap $root $protected
$null=Confirm-DqixSerializedProtectedInputs $root $map $protected
[void][IO.Directory]::CreateDirectory("$out\images")
[void][IO.Directory]::CreateDirectory("$out\proofs")
[IO.File]::WriteAllText("$out\INCOMPLETE.txt",'New additive diagnostic package under verification; not activated.')
try {
    foreach($entry in $source.Manifest.Entries){foreach($context in $entry.Contexts){
        $image=[DqixSymbolLibrary]::RelativeFile((Join-Path $root $SourcePackageRelative),$context.Png)
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName((Join-Path $out $context.Png)))
        [IO.File]::WriteAllBytes((Join-Path $out $context.Png),[IO.File]::ReadAllBytes($image))
    }}
    $ramp=[byte[]]::new(64)
    for($i=1;$i -lt 16;$i++){$ramp[$i*4]=$ramp[$i*4+1]=$ramp[$i*4+2]=$i*17;$ramp[$i*4+3]=255}
    [IO.File]::WriteAllBytes("$out\diagnostic-sRGB-ramp.bin",$ramp)
    $raw['Sources']=@($raw['Sources'])+@(@{Id='user-diagnostic-sRGB-ramp';Path=$PackageRelative+'\diagnostic-sRGB-ramp.bin';SHA256=[DqixSymbolLibrary]::Hash($ramp)})
    $rootFile=@($source.Manifest.Sources|Where-Object Id -eq 'obj-bt3-root')[0]
    $native=[IO.File]::ReadAllBytes((Join-Path $root $rootFile.Path))
    $renders=[Collections.Generic.List[object]]::new()
    foreach($entry in $raw['Entries']){
        if($entry['Family'] -ne 'obj_bt3-en' -or $entry['Index'] -lt 32 -or $entry['Index'] -gt 39){continue}
        if($entry['Contexts'].Length -ne 0){throw 'Diagnostic admission must not replace an existing palette context.'}
        $layout=$entry['Layout']
        $recipe=@{Kind='source-bound-native-index-diagnostic-v1';RootSourceId='obj-bt3-root';PacName='obj_bt3_en.pac';NcgrName='obj_bt.NCGR';NcerName='obj_bt.NCER';NcgrSHA256=$layout['NcgrSHA256'];NcerSHA256=$layout['NcerSHA256'];Cell=$entry['Index'];Mapping=2;SelectorByteScale=128}
        $recipeText=$json.Serialize($recipe)
        $typedEntry=$json.Deserialize($json.Serialize($entry),[DqixSymbolEntry])
        $typedRecipe=$json.Deserialize($recipeText,[DqixSymbolDiagnosticRecipe])
        $image=[DqixSymbolLibrary]::RenderDiagnostic($native,$typedEntry,$typedRecipe,'grayscale')
        try {
            $name='images\diagnostic-'+$entry['Index']+'.png';$path=Join-Path $out $name
            $image.Save($path,[Drawing.Imaging.ImageFormat]::Png)
            $context=@{Id=[DqixSymbolLibrary]::GrayscaleContext;Status='diagnostic-palette-unverified';Png=$name;SHA256=(Get-FileHash $path).Hash;RgbaSHA256=[DqixSymbolLibrary]::RgbaHash($image);PaletteFingerprint=[DqixSymbolLibrary]::Hash($ramp);PaletteSourceIds=@('user-diagnostic-sRGB-ramp');PaletteSourceId='user-diagnostic-sRGB-ramp';PaletteOffset=0;PaletteLength=64;PaletteEncoding='diagnostic-sRGB-index-ramp-v1';Bank=0;IndexZero='transparent';AlphaRule='Native4bpp index0 RGBA0,0,0,0; indices1..15 opaque diagnostic sRGB ramp; NOT GAME PALETTE PROOF';ConsumerProof=$recipeText;EvidenceIds=@('battle-oam','battle-member-binding');ProofPath=$PackageRelative+'\proofs\cell'+$entry['Index']+'.json';ProofSHA256=('0'*64)}
            $entry['Contexts']=@($context);$entry['Label']='UNCATEGORIZED — user-authorized grayscale diagnostic'
            $typedManifest=$json.Deserialize($json.Serialize($raw),[DqixSymbolManifest])
            $typedEntry=@($typedManifest.Entries|Where-Object Id -eq $entry['Id'])[0]
            $proof=@{SchemaVersion=1;Kind='independent-symbol-pixel-proof';SyntheticFixture=$false;EntryId=$entry['Id'];ContextId=$context['Id'];BindingSHA256=[DqixSymbolLibrary]::ComputeBinding($typedManifest,$typedEntry,$typedEntry.Contexts[0]);ProofScope='Native index/OAM byte binding and independently testable diagnostic raster only. NOT GAME PALETTE PROOF.'}
            $proofPath=Join-Path $root $context['ProofPath']
            [IO.File]::WriteAllText($proofPath,$json.Serialize($proof),[Text.UTF8Encoding]::new($false))
            $context['ProofSHA256']=(Get-FileHash $proofPath).Hash
            $renders.Add(@{Id=$entry['Id'];Png=$name;PngSHA256=$context['SHA256'];RgbaSHA256=$context['RgbaSHA256'];Width=$image.Width;Height=$image.Height})
        }finally{$image.Dispose()}
    }
    if($renders.Count -ne 8){throw 'Expected exactly eight bounded diagnostic cells.'}
    $raw['Coverage']='53 canonical identities;21 unchanged proven contexts;8 user-authorized grayscale native-index diagnostics (cells32..39, UNCATEGORIZED, NOT GAME PALETTE PROOF);24 palette-unresolved identities. Cell31 user semantic review does not certify a palette. No guessed debug semantics or game palettes.'
    $raw['Producer']=$raw['Producer']+'; additive user-authorized diagnostic recipes via Build-DqixSymbolDiagnostics'
    [IO.File]::WriteAllText("$out\manifest.json",$json.Serialize($raw),[Text.UTF8Encoding]::new($false))
    $pin=(Get-FileHash "$out\manifest.json").Hash
    [IO.File]::Delete("$out\INCOMPLETE.txt")
    $candidate=[DqixSymbolLibrary]::new($root,$PackageRelative,$pin,$null)
    foreach($entry in $candidate.Manifest.Entries){foreach($context in $entry.Contexts){
        $image=$candidate.ReadNative($entry.Id,$context.Id,$false);$image.Dispose()
    }}
    $validation=Confirm-DqixSerializedProtectedInputs $root $map $protected
    $receipt=@{Status='verified-additive-source-bound-diagnostic-candidate-not-activated';SourceManifestSHA256=$SourceManifestSHA256;ManifestSHA256=$pin;PackageRelative=$PackageRelative;CanonicalIdentities=53;UnchangedProvenContexts=21;DiagnosticContexts=8;PaletteUnresolvedIdentities=24;DiagnosticRenders=$renders.ToArray();ProtectedInputs=$map;ProtectedValidation=$validation;LauncherChanged=$false;PaletteProofAdmissionsAdded=0}
    [IO.File]::WriteAllText("$out\verification.json",($receipt|ConvertTo-Json -Depth 20),[Text.UTF8Encoding]::new($false))
    [pscustomobject]@{Status=$receipt.Status;PackageRelative=$PackageRelative;ManifestSHA256=$pin;ReceiptSHA256=(Get-FileHash "$out\verification.json").Hash}
}catch{
    [IO.File]::WriteAllText("$out\INCOMPLETE.txt",'Candidate validation failed: '+$_.Exception.Message)
    throw
}
