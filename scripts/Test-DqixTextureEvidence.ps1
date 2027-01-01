param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
if (!('DqixGraphics' -as [type])) { Add-Type -Path "$PSScriptRoot\..\src\DqixDesktop\Graphics\DqixGraphics.cs","$PSScriptRoot\..\src\DqixDesktop\Containers\DqixNarc.cs" -ReferencedAssemblies System.Drawing }
if (!('DqixTextureEvidence' -as [type])) { Add-Type -Path "$PSScriptRoot\..\src\DqixDesktop\Graphics\DqixTextureEvidence.cs" -ReferencedAssemblies System.Drawing }
$script:assertions = 0
function Assert([bool]$Condition, [string]$Message) {
    if (!$Condition) { throw "Assertion failed: $Message" }
    $script:assertions++
}
function Pixel($Texture, $Palette, [int]$X, [int]$Y) {
    $bitmap = [DqixTextureEvidence]::Decode($Texture, $Palette)
    try { return $bitmap.GetPixel($X, $Y) }
    finally { $bitmap.Dispose() }
}
function New-SpriteFixture([int]$Version,[int]$Width,[int]$Height,[int]$WidthExponent,[int]$HeightExponent) {
    $bits=if($Version -eq 3){4}else{8};$colors=if($bits -eq 4){16}else{256}
    $pixelBytes=$Width*$Height*$bits/8
    $bytes=[byte[]]::new(4+8+8+$pixelBytes+4+$colors*2)
    [Buffer]::BlockCopy([BitConverter]::GetBytes([uint16]1),0,$bytes,0,2)
    [Buffer]::BlockCopy([BitConverter]::GetBytes([uint16]$Version),0,$bytes,2,2)
    [Buffer]::BlockCopy([BitConverter]::GetBytes([uint16]$Width),0,$bytes,4,2)
    [Buffer]::BlockCopy([BitConverter]::GetBytes([uint16]$Height),0,$bytes,6,2)
    [Buffer]::BlockCopy([BitConverter]::GetBytes([uint16]1),0,$bytes,8,2)
    [Buffer]::BlockCopy([BitConverter]::GetBytes([uint16]$WidthExponent),0,$bytes,16,2)
    [Buffer]::BlockCopy([BitConverter]::GetBytes([uint16]$HeightExponent),0,$bytes,18,2)
    for($i=0;$i -lt $pixelBytes;$i++){$bytes[20+$i]=[byte](($i*7+3)-band 255)}
    $paletteOffset=20+$pixelBytes
    [Buffer]::BlockCopy([BitConverter]::GetBytes([uint32]$colors),0,$bytes,$paletteOffset,4)
    for($i=0;$i -lt $colors;$i++){[Buffer]::BlockCopy([BitConverter]::GetBytes([uint16]($i -band 0x7fff)),0,$bytes,$paletteOffset+4+$i*2,2)}
    return ,$bytes
}
$spriteFixtureRoot=Join-Path $env:TEMP ('dqix-texture-evidence-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($spriteFixtureRoot)
$spritePath=Join-Path $spriteFixtureRoot 'synthetic-v3.spr'
$widePath=Join-Path $spriteFixtureRoot 'synthetic-wide-v4.spr'
[IO.File]::WriteAllBytes($spritePath,(New-SpriteFixture 3 8 8 0 0))
[IO.File]::WriteAllBytes($widePath,(New-SpriteFixture 4 256 128 5 4))
$palette = [DqixTextureEvidence+Palette]::new()
$palette.Name = 'colors'
$palette.Data = [byte[]]::new(512)
[Buffer]::BlockCopy([BitConverter]::GetBytes([uint16]31), 0, $palette.Data, 2, 2)
[Buffer]::BlockCopy([BitConverter]::GetBytes([uint16](31 -shl 5)), 0, $palette.Data, 4, 2)
[Buffer]::BlockCopy([BitConverter]::GetBytes([uint16](31 -shl 10)), 0, $palette.Data, 6, 2)
foreach ($format in 1..7) {
    $texture = [DqixTextureEvidence+Texture]::new()
    $texture.Name = 'fixture'
    $texture.Width = 8; $texture.Height = 8; $texture.Format = $format
    $length = if ($format -in 2,5) { 16 } elseif ($format -eq 3) { 32 } elseif ($format -eq 7) { 128 } else { 64 }
    $texture.Data = [byte[]]::new($length)
    $texture.Extra = [byte[]]::new(8)
    switch ($format) {
        1 { $texture.Data[0] = 225 }
        2 { $texture.Data[0] = 9 }
        3 { $texture.Data[0] = 33 }
        4 { $texture.Data[0] = 1 }
        5 {
            $palette.Offset = 2
            $texture.Data[0] = 0
            $texture.Extra[1] = 128
        }
        6 { $texture.Data[0] = 249 }
        7 { $texture.Data[0] = 31; $texture.Data[1] = 128 }
    }
    $color = Pixel $texture $palette 0 0
    Assert ($color.R -eq 255 -and $color.G -eq 0 -and $color.B -eq 0 -and $color.A -eq 255) "Format $format decodes red/opaque"
    if ($format -in 2,3) {
        $second = Pixel $texture $palette 1 0
        Assert ($second.G -eq 255 -and $second.R -eq 0) "Format $format low bits/nibble first"
    }
    if ($format -in 2,3,4) {
        $texture.Params = 1 -shl 29
        $zero = Pixel $texture $palette 7 7
        Assert ($zero.A -eq 0) "Format $format color-zero alpha"
    }
    if ($format -eq 5) {
        $texture.Data[0] = 14
        $texture.Extra[1] = 64
        $mixed = Pixel $texture $palette 0 0
        Assert ($mixed.R -eq 127 -and $mixed.G -eq 127) 'Compressed mode-1 average'
        $transparent = Pixel $texture $palette 1 0
        Assert ($transparent.A -eq 0) 'Compressed transparent texel'
        $texture.Extra[1] = 192
        $mixed = Pixel $texture $palette 0 0
        Assert ($mixed.R -eq 159 -and $mixed.G -eq 95) 'Compressed mode-3 weighted interpolation'
        $palette.Offset = 0
    }
}
$bad = [DqixTextureEvidence+Texture]::new()
$bad.Format = 4; $bad.Width = 8; $bad.Height = 8; $bad.Data = [byte[]]::new(64)
$bad.Data[0] = 255
$shortPalette = [DqixTextureEvidence+Palette]::new()
$shortPalette.Data = [byte[]]::new(2)
$threw = $false
try { $bitmap = [DqixTextureEvidence]::Decode($bad, $shortPalette); $bitmap.Dispose() }
catch { $threw = $true }
Assert $threw 'Out-of-bounds palette must fail, not silently return black'

$tokens = $null; $errors = $null
$ast = [Management.Automation.Language.Parser]::ParseFile("$PSScriptRoot\..\Get-DqixTextureCandidates.ps1", [ref]$tokens, [ref]$errors)
Assert ($errors.Count -eq 0) 'Collector syntax'
foreach ($function in $ast.FindAll({ param($node) $node -is [Management.Automation.Language.FunctionDefinitionAst] }, $true)) {
    if ($function.Name -in @('Get-Language','Get-Category','Get-References','Resolve-Named','Get-NamedEntryIndex','Get-ArchiveAliasIndex','Split-InfoPaths')) {
        . ([scriptblock]::Create($function.Extent.Text))
    }
}
Assert ((Get-Language 'data\ani\bgds_en.pac > sheet.bncg') -eq 'English') 'Explicit English archive variant'
Assert ((Get-Language 'data\ani\bgds_fr.pac > sheet.bncg') -eq 'fr') 'Explicit French archive variant'
Assert ((Get-Language 'data\enemy\enemy.chr > texture.nsbmd') -eq 'Neutral') 'Do not treat letters inside enemy as language markers'
Assert ((Get-Language 'data\pack\font.gp2 > letters.ncgr') -eq 'Unknown') 'Unidentified font language enters review'
Assert ((Get-Category 'data\enemy\z001.chr > skin.nsbmd') -eq 'Monsters') 'Conservative monster context'
$text = @'
Model 0:
  Found In: C:\source\body.nsbmd
    Material 0:
      Texture: body (matched texture 0)
      Palette: skin (matched palette 0)
Texture 0:
  Name: body
Pattern Animation 0:
  Found In: C:\source\face.nsbtp
      1: body / alternate
'@
$references = @(Get-References $text)
Assert ($references.Count -eq 2) 'Material and pattern references captured'
Assert ($references[0].Palette -eq 'skin' -and $references[1].Palette -eq 'alternate') 'Genuine alternate palette preserved'
$entries = @(
    [pscustomobject]@{ Data = [pscustomobject]@{Name='body'}; Record=[pscustomobject]@{Decoded='a'}; Identity='first' },
    [pscustomobject]@{ Data = [pscustomobject]@{Name='body'}; Record=[pscustomobject]@{Decoded='b'}; Identity='second' }
)
Assert (@(Resolve-Named $entries 'body' 'unknown').Count -eq 0) 'Ambiguous matching names rejected'
Assert (@(Resolve-Named $entries 'body' 'a').Count -eq 1) 'Explicit local source preferred'
$nameIndex = Get-NamedEntryIndex $entries
Assert (@(Resolve-Named $entries 'body' 'unknown' $nameIndex).Count -eq 0) 'Indexed ambiguous names rejected'
Assert (@(Resolve-Named $entries 'body' 'a' $nameIndex).Count -eq 1) 'Indexed explicit local source preferred'
Assert (@(Resolve-Named $entries 'BODY' 'a' $nameIndex).Count -eq 0) 'Indexed names remain case-sensitive'
Assert (@(Resolve-Named $entries 'missing' 'a' $nameIndex).Count -eq 0) 'Indexed missing names rejected'
$sameEntries = @($entries[0],$entries[0])
$sameIndex = Get-NamedEntryIndex $sameEntries
Assert (@(Resolve-Named $sameEntries 'body' 'unknown' $sameIndex).Count -eq 2) 'Indexed byte-identical aliases retained'
$offsetTexture=[DqixTextureEvidence+Texture]::new()
$offsetTexture.Width=8; $offsetTexture.Height=8; $offsetTexture.Format=4
$offsetTexture.Data=[byte[]]::new(64); $offsetTexture.Extra=[byte[]]::new(0)
$offsetTexture.Params=[uint32](4 -shl 26)
$firstIdentity=[DqixTextureEvidence]::ContentIdentity($offsetTexture)
$offsetTexture.Params=$offsetTexture.Params -bor 123
Assert ([DqixTextureEvidence]::ContentIdentity($offsetTexture) -ceq $firstIdentity) 'Storage offsets do not make equal named content ambiguous'
$offsetTexture.Data[0]=1
Assert ([DqixTextureEvidence]::ContentIdentity($offsetTexture) -cne $firstIdentity) 'Different named pixel contents remain ambiguous'
$longPaths = @(1..500 | ForEach-Object { 'C:\' + ('x' * 100) + "\$_.nsbmd" })
$batches = Split-InfoPaths $longPaths
Assert ($batches.Count -gt 1) 'Large Nitro context is batched, not excluded'
$flattened = [Collections.Generic.List[string]]::new()
foreach ($batch in $batches) {
    $arguments = 'info ' + (($batch | ForEach-Object { '"' + $_ + '"' }) -join ' ')
    Assert ($arguments.Length -le 29000) 'Metadata batch stays below Windows command-line limit'
    foreach ($path in $batch) { $flattened.Add($path) }
}
Assert (($flattened.ToArray() -join '|') -ceq ($longPaths -join '|')) 'Metadata batching preserves all paths in order'
$aliasCandidates = @(
    [pscustomobject]@{ Source = 'data\pack.gp2 > body.chr > body.nsbmd' },
    [pscustomobject]@{ Source = 'data\pack.gp2 > body.chr > face.nsbtx' },
    [pscustomobject]@{ Source = 'data\pack.gp2x > body.nsbmd' },
    [pscustomobject]@{ Source = 'data\PACK.gp2 > body.nsbmd' },
    [pscustomobject]@{ Source = 'data\pack.gp2' }
)
$archiveSources = @('data\pack.gp2','data\pack.gp2 > body.chr','data\unused.gp2')
$aliasIndex = Get-ArchiveAliasIndex $aliasCandidates $archiveSources
foreach ($source in $archiveSources) {
    $expected = @($aliasCandidates | Where-Object { $_.Source.StartsWith($source + ' > ', [StringComparison]::Ordinal) })
    $actual = @(if ($aliasIndex.ContainsKey($source)) { $aliasIndex[$source].ToArray() })
    Assert ($actual.Count -eq $expected.Count) "Indexed alias count matches exact prefix: $source"
    for ($i = 0; $i -lt $expected.Count; $i++) {
        Assert ([object]::ReferenceEquals($actual[$i],$expected[$i])) 'Indexed alias preserves candidate identity/order'
    }
}

$resourcePath = "$PSScriptRoot\TEXTURE_EFFECTS\assets\a000005\files\ev999993200.nsbmd"
if (Test-Path -LiteralPath $resourcePath) {
    $resource = [DqixTextureEvidence]::Read($resourcePath)
    $decoded = [DqixTextureEvidence]::Decode($resource.Textures[0], $resource.Palettes[0])
    $original = [Drawing.Bitmap]::new("$PSScriptRoot\TEXTURE_EFFECTS\textures\g000001\ev999993200_01.png")
    try {
        $equal = $decoded.Width -eq $original.Width -and $decoded.Height -eq $original.Height
        for ($y = 0; $y -lt $decoded.Height; $y++) {
            for ($x = 0; $x -lt $decoded.Width; $x++) {
                if ($decoded.GetPixel($x,$y).ToArgb() -ne $original.GetPixel($x,$y).ToArgb()) { $equal = $false }
            }
        }
        Assert $equal 'Actual Nitro texture equals Apicula export pixel-for-pixel'
    }
    finally { $decoded.Dispose(); $original.Dispose() }
}
$sprite = [DqixGraphics]::ReadSprite([IO.File]::ReadAllBytes($spritePath))
$part = $sprite.Frames[0].Parts[0]
$native = [DqixTextureEvidence]::SpritePart($part.Width,$part.Height,$sprite.Bits,$part.Pixels,$sprite.Palette)
$frame = [DqixGraphics]::RenderFrame($sprite,0)
try {
    $equal = $native.Width -eq $frame.Width -and $native.Height -eq $frame.Height
    for ($y=0; $y -lt $native.Height; $y++) {
        for ($x=0; $x -lt $native.Width; $x++) {
            if ($native.GetPixel($x,$y).ToArgb() -ne $frame.GetPixel($x,$y).ToArgb()) { $equal=$false }
        }
    }
    Assert $equal 'Synthetic v3 SPR part retains stored pixels through native-part decode and frame render'
}
finally { $native.Dispose(); $frame.Dispose() }
$wideBytes=[IO.File]::ReadAllBytes($widePath)
$wide=[DqixGraphics]::ReadSprite($wideBytes)
Assert ($wide.Frames[0].Parts[0].Width -eq 256) 'Synthetic v4 SPR selector formula supports 256-wide source parts'
Assert ($wide.PaletteOffset -gt $wide.Frames[0].Parts[0].PixelOffset) 'Wide native sprite walk reaches embedded palette'
$widePart=$wide.Frames[0].Parts[0]
$wideImage=[DqixTextureEvidence]::SpritePart($widePart.Width,$widePart.Height,$wide.Bits,$widePart.Pixels,$wide.Palette)
try { Assert ($wideImage.Width -eq 256 -and $wideImage.Height -eq 128) 'Synthetic wide SPR payload dimensions are retained; fixture does not claim native runtime ordering' }
finally { $wideImage.Dispose() }
Write-Host "$script:assertions texture evidence assertions passed."
