[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$OutputDirectory)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath($OutputDirectory)
if(Test-Path $root){throw 'Fresh test directory required.'}
$null=[IO.Directory]::CreateDirectory($root)
Add-Type -Path "$PSScriptRoot\..\src\DqixDesktop\Graphics\DqixTextureEvidence.cs" -ReferencedAssemblies System.Drawing
$script:assertions=0
function Assert([bool]$Ok,[string]$Message){if(!$Ok){throw $Message};$script:assertions++}
function U16([byte[]]$B,[int]$O,[int]$V){[Buffer]::BlockCopy([BitConverter]::GetBytes([uint16]$V),0,$B,$O,2)}
function U32([byte[]]$B,[int]$O,[uint32]$V){[Buffer]::BlockCopy([BitConverter]::GetBytes($V),0,$B,$O,4)}
function Text([byte[]]$B,[int]$O,[string]$V){$a=[Text.Encoding]::ASCII.GetBytes($V);[Buffer]::BlockCopy($a,0,$B,$O,$a.Length)}
function Dict([byte[]]$B,[int]$O,[int]$N){
    $B[$O+1]=$N; U16 $B ($O+2) (16+24*$N); U16 $B ($O+4) 8;U16 $B ($O+6) (12+4*$N)
    U16 $B ($O+12+4*$N) 4;U16 $B ($O+14+4*$N) (4+4*$N)
}
function Fixture {
    $b=[byte[]]::new(320);Text $b 0 'BMD0';U16 $b 4 0xfeff;U32 $b 8 320
    U16 $b 12 16;U16 $b 14 1;U32 $b 16 20;Text $b 20 'MDL0';U32 $b 24 300
    Dict $b 28 1;U32 $b 48 52;Text $b 52 'model'
    U32 $b 72 248;U32 $b 80 64;$b[96]=1
    U16 $b 136 48;U16 $b 138 112;Dict $b 140 1;U32 $b 160 156;Text $b 164 'material'
    Dict $b 184 2;U16 $b 208 152;$b[210]=1;U16 $b 212 153
    Text $b 216 'texture';Text $b 232 'other'
    Dict $b 248 1;U16 $b 268 154;$b[270]=1;Text $b 272 'palette'
    return ,$b
}
function ReadFixture([string]$Name,[byte[]]$B){
    $p=Join-Path $root $Name;[IO.File]::WriteAllBytes($p,$B)
    return ,([DqixTextureEvidence]::ReadStaticMaterialBindings($p))
}
function Reject([string]$Name,[byte[]]$B){
    $failed=$false;try{$null=ReadFixture $Name $B}catch{$failed=$true}
    Assert $failed "must reject $Name"
}
$b=Fixture;$r=ReadFixture 'positive.nsbmd' $b
Assert ($r.Count -eq 1 -and !$r[0].Reason -and $r[0].MaterialIndex -eq 0) 'common index produces exact pair'
Assert ([Text.Encoding]::ASCII.GetString($r[0].TextureNameBytes).StartsWith('texture')) 'name resolved from texture list, not ordinal'
$b=Fixture;$b[231]=0x82;$r=ReadFixture 'postnul.nsbmd' $b
Assert ($r[0].TextureNameBytes[15] -eq 0x82) 'opaque post-NUL byte retained'
$other=[byte[]]$r[0].TextureNameBytes.Clone();$other[15]=0
Assert (![DqixTextureEvidence]::RawNameEquals($r[0].TextureNameBytes,$other)) 'display-equal raw names remain different'
Assert ([DqixTextureEvidence]::RawNameEquals($r[0].TextureNameBytes,$r[0].TextureNameBytes)) 'raw identity exact'
$tokens=$null;$errors=$null
$ast=[Management.Automation.Language.Parser]::ParseFile("$PSScriptRoot\..\Get-DqixTextureCandidates.ps1",[ref]$tokens,[ref]$errors)
Assert ($errors.Count -eq 0) 'candidate script parses'
$function=$ast.Find({param($node) $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq 'Resolve-StaticNamed'},$true)
. ([scriptblock]::Create($function.Extent.Text))
$local=[pscustomobject]@{Record=[pscustomobject]@{Decoded='local'};Data=[pscustomobject]@{Name='texture';NameBytes=$other}}
$external=[pscustomobject]@{Record=[pscustomobject]@{Decoded='external'};Data=[pscustomobject]@{Name='texture';NameBytes=$r[0].TextureNameBytes}}
Assert (@(Resolve-StaticNamed @($local,$external) $r[0].TextureNameBytes 'local').Count -eq 0) 'external palette context cannot supply a local exact name'
$exact=[pscustomobject]@{Record=[pscustomobject]@{Decoded='local'};Data=[pscustomobject]@{Name='texture';NameBytes=$r[0].TextureNameBytes}}
Assert (@(Resolve-StaticNamed @($local,$exact) $r[0].TextureNameBytes 'local').Count -eq 1) 'duplicate display names are resolved only by all sixteen bytes'
Assert (@(Resolve-StaticNamed @($exact,$exact) $r[0].TextureNameBytes 'local').Count -eq 0) 'duplicate exact dictionary identity is ambiguous even with equal payloads'
$b=Fixture;$b[214]=1;$r=ReadFixture 'conflict.nsbmd' $b
Assert ($r[0].Reason -eq 'conflicting-material-index-lists') 'conflicting texture lists not overwritten'
$b=Fixture;$b[270]=0;$r=ReadFixture 'external-palette.nsbmd' $b
Assert ($r[0].Reason -eq 'material-has-no-palette-list-reference') 'external/co-resident palette is not inferred'
$b=Fixture;$b[210]=0;$r=ReadFixture 'unreferenced.nsbmd' $b
Assert ($r[0].Reason -eq 'material-has-no-texture-list-reference') 'no binding remains explicit'
$b=Fixture;$b[288]=1;Reject 'bad-index.nsbmd' $b
$b=Fixture;U16 $b 208 65535;Reject 'bad-array-bounds.nsbmd' $b
$b=Fixture;U16 $b 208 48;Reject 'index-array-overlaps-dictionary.nsbmd' $b
$b=Fixture;[Buffer]::BlockCopy($b,216,$b,232,16);Reject 'duplicate-raw-dictionary-names.nsbmd' $b
$b=Fixture;U16 $b 190 65535;Reject 'bad-dictionary-bounds.nsbmd' $b
$b=Fixture;U32 $b 72 65535;Reject 'bad-model-bounds.nsbmd' $b
$b=Fixture;U32 $b 48 0;Reject 'bad-model-index-offset.nsbmd' $b
$b=Fixture;U16 $b 252 55;Reject 'bad-dictionary-layout.nsbmd' $b
$texture=[DqixTextureEvidence+Texture]::new()
$texture.Format=3;$texture.Width=8;$texture.Height=8;$texture.Data=[byte[]]::new(32)
for($i=0;$i -lt 32;$i++){$texture.Data[$i]=0x21}
$palette=[DqixTextureEvidence+Palette]::new();$palette.Data=[byte[]]::new(32)
U16 $palette.Data 2 31;U16 $palette.Data 4 992
$bmp=[DqixTextureEvidence]::Decode($texture,$palette)
try{
    for($y=0;$y -lt 8;$y++){for($x=0;$x -lt 8;$x++){
        $expected=if(($x%2)-eq 0){[Drawing.Color]::FromArgb(255,255,0,0)}else{[Drawing.Color]::FromArgb(255,0,255,0)}
        Assert ($bmp.GetPixel($x,$y).ToArgb() -eq $expected.ToArgb()) "independent nibble/palette pixel $x,$y"
    }}
}finally{$bmp.Dispose()}
@{Assertions=$script:assertions;Status='passed';Scope='bounded static raw-name/common-index; no raw admission'} |
    ConvertTo-Json | Set-Content (Join-Path $root 'summary.json') -Encoding UTF8
Write-Host "PASS: $script:assertions assertions"
