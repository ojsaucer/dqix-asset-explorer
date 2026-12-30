[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Workspace,
    [Parameter(Mandatory=$true)][string]$ApiculaPath,
    [Parameter(Mandatory=$true)][string]$OutputJson,
    [string]$TempRoot = (Join-Path ([IO.Path]::GetTempPath()) ('dqix-native-texture-banks-' + [Guid]::NewGuid().ToString('N'))),
    [switch]$MoreTextures
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (!(Test-Path -LiteralPath $Workspace -PathType Container)) { throw "Workspace does not exist: $Workspace" }
if (!(Test-Path -LiteralPath $ApiculaPath -PathType Leaf)) { throw "Apicula does not exist: $ApiculaPath" }
$manifestPath = Join-Path $Workspace 'TEXTURE_EXPORT\files.csv'
if (!(Test-Path -LiteralPath $manifestPath -PathType Leaf)) { throw "Missing manifest: $manifestPath" }
Add-Type -AssemblyName System.Drawing
Add-Type -Path (Join-Path $PSScriptRoot '..\src\DqixDesktop\Graphics\DqixTextureEvidence.cs') -ReferencedAssemblies System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
public sealed class BankPixelResult { public bool Equal; public int DifferentPixels; public string Dimensions; }
public static class BankPixelCompare {
    public static BankPixelResult Compare(string leftPath, string rightPath) {
        using (Bitmap left = new Bitmap(leftPath)) using (Bitmap right = new Bitmap(rightPath)) {
            if (left.Width != right.Width || left.Height != right.Height)
                return new BankPixelResult { Equal = false, Dimensions = left.Width + "x" + left.Height + " vs " + right.Width + "x" + right.Height };
            Rectangle rect = new Rectangle(0, 0, left.Width, left.Height);
            BitmapData a = left.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            BitmapData b = right.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            int different = 0;
            try {
                byte[] ar = new byte[left.Width * 4], br = new byte[right.Width * 4];
                for (int y = 0; y < left.Height; y++) {
                    Marshal.Copy(IntPtr.Add(a.Scan0, y * a.Stride), ar, 0, ar.Length);
                    Marshal.Copy(IntPtr.Add(b.Scan0, y * b.Stride), br, 0, br.Length);
                    for (int x = 0; x < ar.Length; x += 4)
                        if (ar[x] != br[x] || ar[x+1] != br[x+1] || ar[x+2] != br[x+2] || ar[x+3] != br[x+3]) different++;
                }
            } finally { left.UnlockBits(a); right.UnlockBits(b); }
            return new BankPixelResult { Equal = different == 0, DifferentPixels = different, Dimensions = left.Width + "x" + left.Height };
        }
    }
}
'@

$bankNames = @('C01M00T1.nsbtx','C02M00T1.nsbtx','F07M02T1.nsbtx','M02M04T1.nsbtx','D04M02T1.nsbtx')
$manifest = @(Import-Csv -LiteralPath $manifestPath | Where-Object { $_.Status -eq 'nitro-input' -and $_.Signature -eq 'BTX0' })
[IO.Directory]::CreateDirectory($TempRoot) | Out-Null
$results = [Collections.Generic.List[object]]::new()
foreach ($bankName in $bankNames) {
    $rows = @($manifest | Where-Object { $_.Source -match (' > ' + [regex]::Escape($bankName) + ' > ') })
    if ($rows.Count -ne 1) { throw "Expected exactly one manifest row for $bankName; found $($rows.Count)." }
    $bankPath = if ([IO.Path]::IsPathRooted([string]$rows[0].Path)) { [string]$rows[0].Path } else { Join-Path $Workspace $rows[0].Path }
    $folder = Join-Path $TempRoot ([IO.Path]::GetFileNameWithoutExtension($bankName))
    [IO.Directory]::CreateDirectory($folder) | Out-Null
    $apOut = Join-Path $folder 'apicula'
    $nativeOut = Join-Path $folder 'native'
    $disabledOut = Join-Path $folder 'native-default-disabled'
    $disabledRecords = @([DqixNativeTextureBankExporter]::Export($bankPath,$disabledOut,$false))
    if ($disabledRecords.Count -ne 0 -or (Test-Path -LiteralPath $disabledOut)) { throw "Default-disabled native path wrote output for $bankName." }
    $resource = [DqixTextureEvidence]::Read($bankPath)
    $process = Start-Process -FilePath $ApiculaPath -ArgumentList @('convert',('"'+$bankPath+'"'),'--more-textures','-o',('"'+$apOut+'"')) -NoNewWindow -PassThru -Wait
    if ($process.ExitCode -ne 0) { throw "Apicula failed for $bankName with exit $($process.ExitCode)." }
    [IO.Directory]::CreateDirectory($nativeOut) | Out-Null
    $apFiles = @(Get-ChildItem -LiteralPath $apOut -File -Filter '*.png' | Sort-Object Name)
    $nativeNameMap = @{}
    $nativeRecords = @([DqixNativeTextureBankExporter]::Export($bankPath,$nativeOut,[bool]$MoreTextures))
    $unproven = [Collections.Generic.List[string]]::new()
    foreach ($record in $nativeRecords) {
        if ($record.Emitted) {
            $nativeNameMap[[string]$record.TextureName] = [ordered]@{
                textureEntryIndex=[int]$record.TextureEntryIndex; paletteEntryIndex=$(if ([int]$record.PaletteEntryIndex -ge 0) { [int]$record.PaletteEntryIndex } else { $null })
                outputName=[string]$record.OutputName; nameSource='embedded NSBTX texture-name field at texture dictionary entry index'
                paletteSource=$(if ([int]$record.PaletteEntryIndex -ge 0) { 'unique same-bank palette name equal to texture name plus _pl' } else { 'direct color; no palette' })
            }
        } else { $unproven.Add(('texture-index-{0} {1}: {2}' -f $record.TextureEntryIndex,$record.TextureName,$record.Reason)) }
    }
    $nativeWritten = @($nativeRecords | Where-Object { $_.Emitted }).Count
    $apNames = @($apFiles | ForEach-Object { $_.Name })
    $nativeFiles = @(Get-ChildItem -LiteralPath $nativeOut -File -Filter '*.png' | Sort-Object Name)
    $nativeNames = @($nativeFiles | ForEach-Object { $_.Name })
    $matched = @($apNames | Where-Object { $nativeNames -ccontains $_ })
    $missing = @($apNames | Where-Object { $nativeNames -cnotcontains $_ })
    $extra = @($nativeNames | Where-Object { $apNames -cnotcontains $_ })
    $pixelRows = foreach ($name in $matched) {
        $comparison = [BankPixelCompare]::Compare((Join-Path $apOut $name),(Join-Path $nativeOut $name))
        [ordered]@{ name=[string]$name; pixelEqual=[bool]$comparison.Equal; differentPixels=[int]$comparison.DifferentPixels; dimensions=[string]$comparison.Dimensions; embeddedNameProof=$nativeNameMap[[IO.Path]::GetFileNameWithoutExtension($name)] }
    }
    $pixelDifferent = @($pixelRows | Where-Object { !$_.pixelEqual })
    foreach ($name in $missing) { $unproven.Add(('Apicula output {0}: no native emission proved' -f $name)) }
    $results.Add([ordered]@{
        bank=$bankName; source=[string]$rows[0].Source; texturesInBank=@($resource.Textures).Count; palettesInBank=@($resource.Palettes).Count
        apiculaPngs=$apFiles.Count; nativePngsWritten=$nativeWritten; matchedNames=$matched.Count; missingNames=$missing; extraNames=$extra
        pixelEqualCount=@($pixelRows | Where-Object { $_.pixelEqual }).Count; pixelDifferentCount=$pixelDifferent.Count; pixelDifferent=$pixelDifferent
        unprovenNames=@($unproven); emittedNames=@($nativeNameMap.Values); defaultDisabledOutputCount=$disabledRecords.Count; apiculaExitCode=$process.ExitCode
    })
}
$document=[ordered]@{schemaVersion=1; date=(Get-Date).ToUniversalTime().ToString('o'); nativeMoreTexturesEnabled=[bool]$MoreTextures; banks=$results.ToArray()}
$document | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $OutputJson -Encoding UTF8
foreach ($result in $results) {
    Write-Output ('{0}: textures={1}; Apicula={2}; native={3}; matched={4}; pixel-equal={5}; pixel-different={6}; missing={7}; extra={8}; unproven={9}' -f $result.bank,$result.texturesInBank,$result.apiculaPngs,$result.nativePngsWritten,$result.matchedNames,$result.pixelEqualCount,$result.pixelDifferentCount,@($result.missingNames).Count,@($result.extraNames).Count,@($result.unprovenNames).Count)
}
