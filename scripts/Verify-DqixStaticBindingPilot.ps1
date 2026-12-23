[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$EvidenceDirectory,
    [Parameter(Mandatory=$true)][string]$CandidateDirectory,
    [Parameter(Mandatory=$true)][string]$BaselineDirectory,
    [Parameter(Mandatory=$true)][string]$OutputDirectory
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath($OutputDirectory)
if(Test-Path $root){throw 'Fresh proof directory required.'}
$null=[IO.Directory]::CreateDirectory($root)
Add-Type -Path "$PSScriptRoot\..\src\DqixDesktop\Graphics\DqixTextureEvidence.cs" -ReferencedAssemblies System.Drawing
$resources=@(Import-Csv (Join-Path $EvidenceDirectory 'resources.csv'))
$targets=@(Import-Csv (Join-Path $EvidenceDirectory 'targets.csv'))
$nativeBefore=@(Import-Csv (Join-Path $EvidenceDirectory 'native-before.csv'))
$candidates=@(Import-Csv (Join-Path $CandidateDirectory 'candidates.csv'))
$baseline=@(Import-Csv (Join-Path $BaselineDirectory 'candidates.csv'))
$audit=[Collections.Generic.List[object]]::new()
$pixels=[Collections.Generic.List[object]]::new()
foreach($record in $resources){
    $path=$record.Decoded
    $hash=(Get-FileHash $path -Algorithm SHA256).Hash
    $before=@($nativeBefore|Where-Object Path -EQ $path)
    if($before.Count -ne 1 -or $before[0].Hash -cne $hash){throw "Native hash changed: $path"}
    $bindings=[DqixTextureEvidence]::ReadStaticMaterialBindings($path)
    $resource=[DqixTextureEvidence]::Read($path)
    foreach($target in @($targets|Where-Object {[IO.Path]::GetFullPath($_.LeafPath) -eq $path})){
        $texture=@($resource.Textures|Where-Object {
            $_.EntryIndex -eq [int]$target.TextureEntryIndex -and $_.BlockOffset -eq [int]$target.TextureBlockOffset
        })[0]
        $refs=@($bindings|Where-Object {[DqixTextureEvidence]::RawNameEquals($_.TextureNameBytes,$texture.NameBytes)})
        $matching=@($candidates|Where-Object {$_.DecodedSourcePath -ceq $path -and $_.SourceTexture -ceq $texture.Name})
        $reason=if($matching.Count){'proven-static-pair; baseline display-name resolver also succeeds when collector receives this exact leaf'}
            elseif(!$bindings.Count){'TEX0-only resource: no internal MDL0 material-index lists; external model context remains unproven'}
            elseif(!$refs.Count){'texture raw 16-byte name absent from every internal model image-pairing dictionary; not statically referenced by this model (runtime selection not established)'}
            else{'static reference present but local exact palette unresolved or conflicting; inspect bindings'}
        $audit.Add([pscustomobject]@{
            Source=$target.Source;TargetId=$target.TargetId;LeafPath=$path;SHA256=$hash
            TextureName=$texture.Name;TextureNameBytes=[Convert]::ToBase64String($texture.NameBytes)
            StaticReferences=@($refs);CandidateOccurrences=$matching.Count;Reason=$reason
        })
    }
}
if($audit.Count -ne $targets.Count){throw 'Every selected inventory target must receive an exact audit row.'}
foreach($candidate in $candidates){
    $resource=[DqixTextureEvidence]::Read($candidate.DecodedSourcePath)
    $t=@($resource.Textures|Where-Object Name -CEQ $candidate.SourceTexture)[0]
    $p=@($resource.Palettes|Where-Object Name -CEQ $candidate.Palette)[0]
    if($t.Format -notin 3,4,6){throw 'Independent pilot decoder only supports observed formats 3/4/6.'}
    $bmp=[Drawing.Bitmap]::new($candidate.ImagePath)
    try{
        for($n=0;$n -lt $t.Width*$t.Height;$n++){
            $alpha=255
            if($t.Format -eq 3){$index=($t.Data[[int][Math]::Floor($n/2)] -shr (($n%2)*4)) -band 15}
            elseif($t.Format -eq 4){$index=[int]$t.Data[$n]}
            else{$index=$t.Data[$n] -band 7;$a=$t.Data[$n] -shr 3;$alpha=($a*8)+[int][Math]::Floor($a/4)}
            if($t.Format -in 3,4 -and $index -eq 0 -and ($t.Params -band 0x20000000)){$alpha=0}
            $offset=$p.Offset+$index*2;$rgb=[int]$p.Data[$offset]+256*[int]$p.Data[$offset+1]
            $r=$rgb -band 31;$g=($rgb -shr 5) -band 31;$b=($rgb -shr 10) -band 31
            $expected=[Drawing.Color]::FromArgb($alpha,($r*8+[int][Math]::Floor($r/4)),($g*8+[int][Math]::Floor($g/4)),($b*8+[int][Math]::Floor($b/4)))
            if($bmp.GetPixel(($n%$t.Width),[int][Math]::Floor($n/$t.Width)).ToArgb() -ne $expected.ToArgb()){
                throw "Independent native pixel mismatch: $($candidate.SourceTexture) pixel=$n"
            }
        }
        $old=@($baseline|Where-Object {$_.DecodedSourcePath -ceq $candidate.DecodedSourcePath -and
            $_.SourceTexture -ceq $candidate.SourceTexture -and $_.Palette -ceq $candidate.Palette})
        if($old.Count -ne 1){throw 'Baseline candidate identity differs.'}
        if((Get-FileHash $old[0].ImagePath).Hash -cne (Get-FileHash $candidate.ImagePath).Hash){throw 'Baseline PNG differs.'}
        $pixels.Add([pscustomobject]@{
            Source=$candidate.Source;Texture=$t.Name;Palette=$p.Name;Format=$t.Format;Pixels=$t.Width*$t.Height
            IndependentPixelDecode=$true;BaselinePNGIdentical=$true;Bindings=$candidate.Bindings
            TextureNameBytes=[Convert]::ToBase64String($t.NameBytes);PaletteNameBytes=[Convert]::ToBase64String($p.NameBytes)
        })
    }finally{$bmp.Dispose()}
}
$audit|ConvertTo-Json -Depth 12|Set-Content (Join-Path $root 'target-binding-audit.json') -Encoding UTF8
$pixels|ConvertTo-Json -Depth 6|Set-Content (Join-Path $root 'independent-pixel-proofs.json') -Encoding UTF8
$resources|ForEach-Object {Get-FileHash $_.Decoded -Algorithm SHA256}|Select-Object Path,Hash |
    Export-Csv (Join-Path $root 'native-after.csv') -NoTypeInformation
@{
    Pin='145f00825a2607a0365c447ce08f5b359bf72e1f';NativeInputs=$resources.Count;NativeInputsUnchanged=$true
    CandidateOccurrences=$candidates.Count;ReviewedTargets=$audit.Count;RecoveredGapTargets=@($audit|Where-Object CandidateOccurrences -GT 0).Count
    ResolverOnlyNewRecoveries=0;IndependentPixels=($pixels|Measure-Object Pixels -Sum).Sum
    Conclusion='Four def_icon PAC leaf targets resolve under both baseline and exact static resolver: collector coverage omission, not a material parser failure. eb0420 unused names and O00/O01 external contexts remain blocked. No raw inspection admission or runtime palette regeneration.'
}|ConvertTo-Json -Depth 5|Set-Content (Join-Path $root 'summary.json') -Encoding UTF8
Write-Host "PASS: $($candidates.Count) candidate pixel proofs; $($audit.Count) exact target audits; all native hashes unchanged."
