<#
.SYNOPSIS
Encodes actual PNG pixels into a fresh copied native resource and writes a JSON proof.
.DESCRIPTION
Original resource metadata and palette are read using the existing helpers. Dimensions
and RGBA must match exactly; no quantization, resizing, new palettes or ROM writes.
Nitro indexed formats 2/3/4/6, SPR native parts and complete tiled BNCG/NCGR are supported.
Format 5 is explicitly unsupported. All outputs go to a fresh session roundtrip directory.
.EXAMPLE
.\Invoke-DqixTextureRoundTrip.ps1 -Kind sprite-part -SourcePath body.spr -PngPath edited.png -Frame 0 -Part 0
#>
param(
    [Parameter(Mandatory)][ValidateSet('nitro-texture','sprite-part','native-tile-sheet')][string]$Kind,
    [Parameter(Mandatory)][string]$SourcePath,
    [Parameter(Mandatory)][string]$PngPath,
    [string]$PalettePath,
    [int]$TextureIndex = 0,
    [int]$PaletteIndex = 0,
    [int]$Frame = 0,
    [int]$Part = 0,
    [int]$Bank = 0,
    [string]$SessionFilesRoot = ''
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($SessionFilesRoot)) {
    . "$PSScriptRoot\DqixTestOutput.ps1"
    $SessionFilesRoot = New-DqixTestRun 'itrt'
}
if (!('DqixTextureRoundTrip' -as [type]) -and (('DqixGraphics' -as [type]) -or ('DqixTextureEvidence' -as [type]))) {
    $arguments=@('-NoProfile','-ExecutionPolicy','Bypass','-File',$PSCommandPath,'-Kind',$Kind,'-SourcePath',$SourcePath,'-PngPath',$PngPath,
        '-TextureIndex',$TextureIndex,'-PaletteIndex',$PaletteIndex,'-Frame',$Frame,'-Part',$Part,'-Bank',$Bank,'-SessionFilesRoot',$SessionFilesRoot)
    if($PalettePath){$arguments+=@('-PalettePath',$PalettePath)}
    & (Join-Path $PSHOME 'powershell.exe') @arguments
    if($LASTEXITCODE -ne 0){throw "Isolated round-trip encode failed ($LASTEXITCODE)."}
    return
}
Add-Type -AssemblyName System.Drawing
if (!('DqixTextureRoundTrip' -as [type])) {
    Add-Type -Path "$PSScriptRoot\..\src\DqixDesktop\Graphics\DqixGraphics.cs","$PSScriptRoot\..\src\DqixDesktop\Containers\DqixNarc.cs","$PSScriptRoot\..\src\DqixDesktop\Graphics\DqixTextureEvidence.cs","$PSScriptRoot\..\src\DqixDesktop\Analysis\DqixTextureRoundTrip.cs" -ReferencedAssemblies System.Drawing
}
$metadata=switch($Kind) {
    'nitro-texture' { [DqixTextureRoundTrip]::Nitro($SourcePath,$TextureIndex,$PaletteIndex) }
    'sprite-part' { [DqixTextureRoundTrip]::SpritePart($SourcePath,$Frame,$Part) }
    'native-tile-sheet' { [DqixTextureRoundTrip]::TileSheet($SourcePath,$PalettePath,$Bank) }
}
$root=Join-Path $SessionFilesRoot ('roundtrip-tests\encode-' + [guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory -Path $root
$output=Join-Path $root ('copied-resource' + [IO.Path]::GetExtension($SourcePath))
$proof=[DqixTextureRoundTrip]::EncodePng($metadata,$PngPath,$output)
$reportPath=Join-Path $root 'report.json'
[ordered]@{
    SchemaVersion=1; Status='verified'; CreatedUtc=[DateTime]::UtcNow.ToString('o')
    Metadata=$metadata; Proof=$proof; Capabilities=[DqixTextureRoundTrip]::Capabilities()
    Limitations=@('Copied native resource only; no original writes, variable-size archive rebuild or ROM reinsertion.',
        'Pixel-exact helper decode verification is not evidence of in-game validity.')
} | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $reportPath -Encoding UTF8
[pscustomobject]@{Status='verified';ChangedBytes=$proof.ChangedBytes;Output=$output;Report=$reportPath}
