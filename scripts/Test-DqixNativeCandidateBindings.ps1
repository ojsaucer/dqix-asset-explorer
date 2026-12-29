[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$ModelPath)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (!(Test-Path -LiteralPath $ModelPath -PathType Leaf)) {
    Write-Output "SKIP native Nitro binding regression: model does not exist: $ModelPath"
    exit 0
}
Add-Type -AssemblyName System.Drawing
Add-Type -Path (Join-Path $PSScriptRoot '..\src\DqixDesktop\Graphics\DqixTextureEvidence.cs') -ReferencedAssemblies System.Drawing
$resource = [DqixTextureEvidence]::Read($ModelPath)
$bindings = @([DqixTextureEvidence]::ReadStaticMaterialBindings($ModelPath))
if ($resource.Textures.Count -ne 2 -or $resource.Palettes.Count -ne 2) {
    throw "Expected 2 native textures and 2 palettes; got $($resource.Textures.Count) and $($resource.Palettes.Count)."
}
if ($bindings.Count -ne 2 -or @($bindings | Where-Object { $_.Reason }).Count -ne 0) {
    throw "Expected 2 usable native material bindings; got $($bindings.Count), refused $(@($bindings | Where-Object { $_.Reason }).Count)."
}
$actual = @($bindings | ForEach-Object {
    [DqixTextureEvidence]::ReadTrimmedName($_.TextureNameBytes) + '/' +
        [DqixTextureEvidence]::ReadTrimmedName($_.PaletteNameBytes)
} | Sort-Object)
$expected = @('T00GDS01/T00GDS01_pl','T00GDS03/T00GDS03_pl' | Sort-Object)
if (($actual -join '|') -cne ($expected -join '|')) {
    throw "Native material pair mismatch: actual=$($actual -join ',') expected=$($expected -join ',')."
}
$out = Join-Path ([IO.Path]::GetTempPath()) ('dqix-native-bindings-' + [Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($out) | Out-Null
try {
    $names = @{}
    foreach ($binding in $bindings) {
        $textureName = [DqixTextureEvidence]::ReadTrimmedName($binding.TextureNameBytes)
        $paletteName = [DqixTextureEvidence]::ReadTrimmedName($binding.PaletteNameBytes)
        $textures = @($resource.Textures | Where-Object {
            [DqixTextureEvidence]::ReadTrimmedName($_.NameBytes) -ceq $textureName
        })
        $palettes = @($resource.Palettes | Where-Object {
            [DqixTextureEvidence]::ReadTrimmedName($_.NameBytes) -ceq $paletteName
        })
        if ($textures.Count -ne 1 -or $palettes.Count -ne 1) {
            throw "Native material pair is absent or ambiguous: $textureName/$paletteName."
        }
        $bitmap = [DqixTextureEvidence]::Decode($textures[0], $palettes[0])
        try {
            $bitmap.Save((Join-Path $out ($textureName + '.png')), [Drawing.Imaging.ImageFormat]::Png)
            $names[$textureName] = "$($bitmap.Width)x$($bitmap.Height)"
        } finally { $bitmap.Dispose() }
    }
    if ($names.Count -ne 2) { throw "Expected 2 unique native texture outputs; got $($names.Count)." }
    if ($names['T00GDS01'] -cne '32x32' -or $names['T00GDS03'] -cne '32x16') {
        throw "Native output dimensions differ: $($names | ConvertTo-Json -Compress)."
    }
    Write-Output 'PASS native Nitro binding regression: 2 textures, 2 palettes, 2 material pairs, 2 decoded PNGs (32x32 and 32x16).'
} finally {
    if (Test-Path -LiteralPath $out) { Remove-Item -LiteralPath $out -Recurse -Force }
}
