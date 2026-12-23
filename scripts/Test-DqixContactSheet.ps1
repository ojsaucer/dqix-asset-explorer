[CmdletBinding()]
param([string]$Workspace)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if(!$Workspace){$Workspace = (Split-Path -Parent $PSScriptRoot)}
Add-Type -Path (Join-Path $Workspace 'src\DqixDesktop\Analysis\DqixContactSheet.cs') -ReferencedAssemblies System.Drawing
$proof=Join-Path $Workspace 'TEXTURE_LIBRARY_V2.work\ui-symbol-recovery-20261014'
$run=Join-Path $Workspace ('TEXTURE_LIBRARY_V2.work\symbol-palettes-20261014\contact-'+[guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($run)|Out-Null
$checks=0
function Assert([string]$Name,[bool]$Passed){if(!$Passed){throw "FAIL: $Name"};$script:checks++}
$entries=[Collections.Generic.List[DqixContactSheet+Entry]]::new()
$hashes=@{}
for($i=0;$i -lt 40;$i++){
    $entry=[DqixContactSheet+Entry]::new()
    $entry.Label="battle-en cell=$i";$entry.Path=Join-Path $proof ('battle-en-cell-{0:D3}-index-ramp.png' -f $i)
    $hashes[$entry.Path]=(Get-FileHash -LiteralPath $entry.Path).Hash
    $entries.Add($entry)
}
$output=Join-Path $run 'battle-en-cells.png'
$slots=[DqixContactSheet]::Write($entries.ToArray(),$output,'Native cells; diagnostic grayscale, NOT verified game colors',10,3)
$image=[Drawing.Bitmap]::new($output)
try{
    for($i=0;$i -lt $slots.Count;$i++){
        $slot=$slots[$i]
        Assert "Native image fits in slot $i" ($slot.Bounds.Contains($slot.ImageBounds))
        Assert "Label fits in slot $i" ($slot.Bounds.Contains($slot.LabelBounds))
        Assert "Image does not overlap label $i" (!$slot.ImageBounds.IntersectsWith($slot.LabelBounds))
        if($i%10 -lt 9){Assert "Adjacent images do not overlap $i" (!$slot.ImageBounds.IntersectsWith($slots[$i+1].ImageBounds))}
        $source=[Drawing.Bitmap]::new($entries[$i].Path)
        try{
            $zoom=$slot.ImageBounds.Width/$source.Width
            Assert "Zoom is integer and native aspect preserved $i" ($zoom -ge 1 -and $zoom -eq [int]$zoom -and $slot.ImageBounds.Height -eq $source.Height*$zoom)
            for($y=0;$y -lt $source.Height;$y++){for($x=0;$x -lt $source.Width;$x++){
                $pixel=$source.GetPixel($x,$y)
                if($pixel.A -eq 255){
                    Assert "Exact opaque diagnostic pixel $i/$x/$y" ($image.GetPixel($slot.ImageBounds.X+$x*$zoom,$slot.ImageBounds.Y+$y*$zoom).ToArgb() -eq $pixel.ToArgb())
                }
            }}
        }finally{$source.Dispose()}
        Assert "Source PNG unchanged $i" ((Get-FileHash -LiteralPath $entries[$i].Path).Hash -eq $hashes[$entries[$i].Path])
    }
    Assert 'Reported cell20 cannot overlap cell21 slot' (!$slots[20].ImageBounds.IntersectsWith($slots[21].Bounds))
}finally{$image.Dispose()}
$fixtures=[Collections.Generic.List[DqixContactSheet+Entry]]::new()
foreach($spec in @(@{Name='wide';Width=240;Color=[Drawing.Color]::Red},@{Name='small';Width=16;Color=[Drawing.Color]::Lime})){
    $path=Join-Path $run ($spec.Name+'.png')
    $bitmap=[Drawing.Bitmap]::new($spec.Width,16)
    try{
        $g=[Drawing.Graphics]::FromImage($bitmap)
        try{$g.Clear($spec.Color)}finally{$g.Dispose()}
        $bitmap.Save($path,[Drawing.Imaging.ImageFormat]::Png)
    }finally{$bitmap.Dispose()}
    $entry=[DqixContactSheet+Entry]::new();$entry.Label=$spec.Name;$entry.Path=$path;$fixtures.Add($entry)
}
$fixtureOutput=Join-Path $run 'adjacent-fixtures.png'
$fixtureSlots=[DqixContactSheet]::Write($fixtures.ToArray(),$fixtureOutput,'Synthetic slot isolation',2,3)
$fixtureBitmap=[Drawing.Bitmap]::new($fixtureOutput)
try{
    Assert 'Wide source is displayed at native size without fractional resampling' ($fixtureSlots[0].ImageBounds.Width -eq 240)
    Assert 'Wide image stays outside next slot' (!$fixtureSlots[0].ImageBounds.IntersectsWith($fixtureSlots[1].Bounds))
    for($y=$fixtureSlots[0].ImageBounds.Top;$y -lt $fixtureSlots[0].ImageBounds.Bottom;$y++){
        for($x=$fixtureSlots[0].ImageBounds.Right;$x -lt $fixtureSlots[1].ImageBounds.Left;$x++){
            Assert "Inter-slot gutter has no source-image bleed $x/$y" ($fixtureBitmap.GetPixel($x,$y).ToArgb() -eq [Drawing.Color]::FromArgb(48,48,48).ToArgb())
        }
    }
    for($i=0;$i -lt $fixtureSlots.Count;$i++){
        $bounds=$fixtureSlots[$i].ImageBounds
        $expected=if($i -eq 0){[Drawing.Color]::Red}else{[Drawing.Color]::Lime}
        for($y=$bounds.Top;$y -lt $bounds.Bottom;$y++){for($x=$bounds.Left;$x -lt $bounds.Right;$x++){
            Assert "Nearest-neighbor fixture color preserved $i/$x/$y" ($fixtureBitmap.GetPixel($x,$y).ToArgb() -eq $expected.ToArgb())
        }}
    }
}finally{$fixtureBitmap.Dispose()}
$rejected=$false
try{[DqixContactSheet]::Write($fixtures.ToArray(),(Join-Path $run 'invalid.png'),'Invalid',0,3)|Out-Null}catch{$rejected=$_.Exception.ToString() -match 'Invalid contact-sheet limits'}
Assert 'Invalid column count rejects explicitly' $rejected
$rejected=$false
try{[DqixContactSheet]::Write($fixtures.ToArray(),(Join-Path $run 'invalid.png'),'Invalid',2,0)|Out-Null}catch{$rejected=$_.Exception.ToString() -match 'Invalid contact-sheet limits'}
Assert 'Zero display zoom rejects explicitly' $rejected
foreach($name in @('wide.png','small.png')){Remove-Item -LiteralPath (Join-Path $run $name)}
[pscustomobject]@{Status='passed';Checks=$checks;Output=$output;SourceHashes=$hashes;HelperSHA256=(Get-FileHash -LiteralPath (Join-Path $Workspace 'src\DqixDesktop\Analysis\DqixContactSheet.cs')).Hash;Qualification='Presentation only; original source PNGs unchanged. No palette or new native-color claim.'}|
    ConvertTo-Json -Depth 5|Set-Content -LiteralPath (Join-Path $run 'completion.json') -Encoding UTF8
Write-Output "PASS: $checks checks. Corrected sheet: $output"
