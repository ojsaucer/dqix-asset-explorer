[CmdletBinding()]
param(
    [string]$ModelPath = '',
    [string[]]$PatternPaths = @(),
    [string]$BatchReport = ''
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (![String]::IsNullOrWhiteSpace($ModelPath) -and !(Test-Path -LiteralPath $ModelPath -PathType Leaf)) {
    throw "Model input does not exist: $ModelPath"
}
if ([String]::IsNullOrWhiteSpace($ModelPath) -and $PatternPaths.Count -eq 0 -and [String]::IsNullOrWhiteSpace($BatchReport)) {
    throw 'Supply a model, pattern inputs, or a batch report.'
}
Add-Type -AssemblyName System.Drawing
Add-Type -Path (Join-Path $PSScriptRoot '..\src\DqixDesktop\Graphics\DqixTextureEvidence.cs') -ReferencedAssemblies System.Drawing
Add-Type -Path (Join-Path $PSScriptRoot '..\src\DqixDesktop\Preparation\DqixNativeNitroPatternReader.cs')
if ([String]::IsNullOrWhiteSpace($ModelPath)) {
    $patternContextCount=0; $patternReferenceCount=0
    foreach($patternPath in $PatternPaths) {
        $refs=@([Dqix.Preparation.DqixNativeNitroPatternReader]::Read([IO.File]::ReadAllBytes($patternPath)))
        if ($refs.Count -eq 0) { throw "Native pattern reader returned no references for $patternPath" }
        $patternContextCount++; $patternReferenceCount += $refs.Count
    }
    if ($patternContextCount -lt 10) { throw "Pattern regression needs at least 10 real contexts; got $patternContextCount." }
    if (![String]::IsNullOrWhiteSpace($BatchReport)) {
        $batch=Get-Content -LiteralPath $BatchReport -Raw|ConvertFrom-Json
        if ($batch.contexts.Count -lt 200 -or $batch.patternAnimationContexts -lt 10) { throw "Batch coverage is too small: contexts=$($batch.contexts.Count), pattern=$($batch.patternAnimationContexts)." }
        if ($batch.nativePixelEqualContexts + $batch.nativePixelDifferentContexts -ne $batch.contexts.Count) { throw 'Batch parity totals do not reconcile.' }
        if ($batch.nativePixelDifferentContexts -ne 0 -or $batch.nativePixelEqualContexts -ne $batch.contexts.Count) {
            throw "Batch parity mismatch: equal=$($batch.nativePixelEqualContexts), different=$($batch.nativePixelDifferentContexts)."
        }
        if ($batch.peakTempBytesObserved -gt ([long]500*1MB)) { throw "Temp budget exceeded: $($batch.peakTempBytesObserved) bytes." }
        foreach($context in $batch.contexts) {
            if ($context.apicula.pngCount -ne $context.native.pngCount -or $context.parity.missingFromNative.Count -gt 0 -or $context.parity.extraInNative.Count -gt 0 -or $context.native.unresolvedReferences.Count -gt 0) { throw "PNG names/counts/references differ for $($context.context)." }
            if (@($context.parity.pixelComparisons|Where-Object {!$_.equal -or $_.differentPixels -ne 0}).Count -gt 0) { throw "Pixel differences found for $($context.context)." }
        }
        $scopeContext=@($batch.contexts|Where-Object {$_.context -ceq 'a001449'})
        if($scopeContext.Count -ne 1){throw 'Batch report must contain exactly one a001449 model-scope regression context.'}
        $scope=$scopeContext[0]
        $expectedNames=@('kanoke.png','T00GDS01.png','T00GDS011.png','T00GDS02.png','T00GDS021.png'|Sort-Object)
        $actualApicula=@($scope.apicula.pngs|ForEach-Object {$_.name}|Sort-Object)
        $actualNative=@($scope.native.pngs|ForEach-Object {$_.name}|Sort-Object)
        if(($actualApicula -join '|') -cne ($expectedNames -join '|') -or ($actualNative -join '|') -cne ($expectedNames -join '|') -or $scope.parity.pixelComparisons.Count -ne 5){
            throw "a001449 per-model scope output mismatch: apicula=$($actualApicula -join ',') native=$($actualNative -join ',')."
        }
        if(@($scope.parity.pixelComparisons|Where-Object {!$_.equal -or $_.differentPixels -ne 0}).Count -ne 0){throw 'a001449 model-scoped pixel parity failed.'}
    }
    Write-Output "PASS native BTP0 regression: contexts=$patternContextCount, references=$patternReferenceCount; batch contexts=$($batch.contexts.Count), exact=$($batch.nativePixelEqualContexts), different=$($batch.nativePixelDifferentContexts)."
    exit 0
}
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
    $patternContextCount = 0
    $patternReferenceCount = 0
    foreach ($patternPath in $PatternPaths) {
        if (!(Test-Path -LiteralPath $patternPath -PathType Leaf)) { throw "Pattern input does not exist: $patternPath" }
        $refs = @([Dqix.Preparation.DqixNativeNitroPatternReader]::Read([IO.File]::ReadAllBytes($patternPath)))
        if ($refs.Count -eq 0) { throw "Native pattern reader returned no references for $patternPath" }
        $patternContextCount++
        $patternReferenceCount += $refs.Count
    }
    if ($patternContextCount -gt 0 -and $patternContextCount -lt 10) {
        throw "Pattern regression needs at least 10 real contexts when supplied; got $patternContextCount."
    }
    if (![String]::IsNullOrWhiteSpace($BatchReport)) {
        $batch = Get-Content -LiteralPath $BatchReport -Raw | ConvertFrom-Json
        if ($batch.contexts.Count -lt 200 -or $batch.patternAnimationContexts -lt 10) {
            throw "Batch report is below requested coverage: contexts=$($batch.contexts.Count), pattern=$($batch.patternAnimationContexts)."
        }
        if ($batch.nativePixelEqualContexts + $batch.nativePixelDifferentContexts -ne $batch.contexts.Count) {
            throw 'Batch report pixel-comparison totals do not reconcile.'
        }
        if ($batch.nativePixelDifferentContexts -ne 0 -or $batch.nativePixelEqualContexts -ne $batch.contexts.Count) {
            throw "Batch parity mismatch: equal=$($batch.nativePixelEqualContexts), different=$($batch.nativePixelDifferentContexts)."
        }
        if ($batch.peakTempBytesObserved -gt ([long]500 * 1MB)) {
            throw "Batch temp budget exceeded: peak=$($batch.peakTempBytesObserved) bytes."
        }
        foreach ($context in $batch.contexts) {
            if ($context.apicula.pngCount -ne $context.native.pngCount -or $context.parity.missingFromNative.Count -gt 0 -or $context.parity.extraInNative.Count -gt 0 -or $context.native.unresolvedReferences.Count -gt 0) {
                throw "Batch PNG names/counts differ for $($context.context)."
            }
            if (@($context.parity.pixelComparisons | Where-Object { !$_.equal -or $_.differentPixels -ne 0 }).Count -gt 0) {
                throw "Batch pixel differences found for $($context.context)."
            }
        }
        $scopeContext=@($batch.contexts|Where-Object {$_.context -ceq 'a001449'})
        if($scopeContext.Count -ne 1){throw 'Batch report must contain exactly one a001449 model-scope regression context.'}
        $scope=$scopeContext[0]
        $expectedNames=@('kanoke.png','T00GDS01.png','T00GDS011.png','T00GDS02.png','T00GDS021.png'|Sort-Object)
        $actualApicula=@($scope.apicula.pngs|ForEach-Object {$_.name}|Sort-Object)
        $actualNative=@($scope.native.pngs|ForEach-Object {$_.name}|Sort-Object)
        if(($actualApicula -join '|') -cne ($expectedNames -join '|') -or ($actualNative -join '|') -cne ($expectedNames -join '|') -or $scope.parity.pixelComparisons.Count -ne 5){
            throw "a001449 per-model scope output mismatch: apicula=$($actualApicula -join ',') native=$($actualNative -join ',')."
        }
        if(@($scope.parity.pixelComparisons|Where-Object {!$_.equal -or $_.differentPixels -ne 0}).Count -ne 0){throw 'a001449 model-scoped pixel parity failed.'}
    }
    Write-Output "PASS native Nitro binding regression: 2 textures, 2 palettes, 2 material pairs, 2 decoded PNGs (32x32 and 32x16); pattern contexts=$patternContextCount references=$patternReferenceCount."
} finally {
    if (Test-Path -LiteralPath $out) { Remove-Item -LiteralPath $out -Recurse -Force }
}
